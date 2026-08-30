using System.Net;
using LSCore.Auth.Key.DependencyInjection;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Exceptions;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// Nothing in LSCore enforces the order its middleware has to be registered in, and the failure
/// modes of getting it wrong range from a 500 instead of a 401 to an endpoint that is silently
/// not guarded at all. These tests pin every one of them.
/// </summary>
public class MiddlewareOrderingTests
{
	/// <summary>Every LSCore auth module registered, with nothing yet said about pipeline order.</summary>
	private static MiddlewarePipelineBuilder FullStack() =>
		new MiddlewarePipelineBuilder().AddUserPass().AddKey().AddRole().AddPermission();

	private static readonly object[] AdminOnly =
	[
		AuthEndpointMetadata.Role(TestRole.Admin),
		AuthEndpointMetadata.Permission(true, TestPermission.Read, TestPermission.Write),
	];

	[Fact]
	public async Task Canonical_order_authenticates_and_authorizes_in_one_pass()
	{
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.MapGet("/guarded", AuthPipeline.WriteAuthContext, AdminOnly)
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", bearer: AuthPipeline.AccessToken());

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe($"{AuthPipeline.Admin}/User");
	}

	[Fact]
	public async Task Canonical_order_answers_a_credential_less_request_with_401()
	{
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.MapGet("/guarded", AuthPipeline.WriteAuthContext, AdminOnly)
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Canonical_order_answers_an_insufficient_role_with_403()
	{
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get(
			"/guarded",
			bearer: AuthPipeline.AccessToken(AuthPipeline.Reader)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Exceptions_handler_registered_after_the_auth_middleware_never_sees_the_throw()
	{
		// The auth middleware throws before control ever reaches the handler, so the exception
		// escapes the pipeline unmapped. In a hosted application that is an unhandled 500 -- and
		// a stack trace in the log -- where a 401 was meant.
		await using var pipeline = await FullStack()
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		await Should.ThrowAsync<LSCoreUnauthenticatedException>(() =>
			pipeline.Client.Get("/guarded")
		);
	}

	[Fact]
	public async Task Role_middleware_registered_before_userpass_rejects_an_authenticated_user()
	{
		// UseLSCoreAuthUserPass is what fills in LSCoreAuthContextEntity. Ahead of it the role
		// middleware finds an empty context, and a perfectly valid token is answered with a 401.
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", bearer: AuthPipeline.AccessToken());

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Permission_middleware_registered_before_userpass_rejects_an_authenticated_user()
	{
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Permission(true, TestPermission.Read))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", bearer: AuthPipeline.AccessToken());

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task UseAuthentication_registered_by_hand_as_well_changes_nothing()
	{
		// UseLSCoreAuthUserPass calls UseAuthentication itself. Calling it again is harmless: the
		// second run sees an already authenticated principal and leaves it alone.
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseAuthentication())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", AuthPipeline.WriteAuthContext, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", bearer: AuthPipeline.AccessToken());

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe($"{AuthPipeline.Admin}/User");
	}

	[Fact]
	public async Task Key_middleware_registered_before_routing_leaves_the_endpoint_unguarded()
	{
		// Before UseRouting there is no matched endpoint, so GetEndpoint() is null and the
		// [LSCoreAuth] metadata is invisible. The middleware concludes the endpoint needs no
		// credential and calls next. Nothing is logged and nothing fails: in production every
		// guarded endpoint in the application is simply open.
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddKey(breakOnFailedAuth: true)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Use(app => app.UseLSCoreAuthKey())
			.UseRouting()
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe("ok");
	}

	[Fact]
	public async Task Userpass_middleware_registered_before_routing_leaves_the_endpoint_unguarded()
	{
		// Same silent bypass, on the JWT side.
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.UseRouting()
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Role_middleware_registered_before_routing_leaves_the_endpoint_unguarded()
	{
		// The role middleware reads its attribute from the endpoint too, so ahead of routing it
		// waves through a request from someone with no role at all.
		await using var pipeline = await FullStack()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.UseRouting()
			.MapGet("/guarded", null, AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Key_middleware_with_AuthAll_still_guards_before_routing()
	{
		// AuthAll skips the metadata lookup entirely, which is the only thing that keeps a
		// pre-routing registration safe.
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddKey(breakOnFailedAuth: true, authAll: true)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Use(app => app.UseLSCoreAuthKey())
			.UseRouting()
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Userpass_middleware_with_AuthAll_still_guards_before_routing()
	{
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddUserPass(configuration => configuration.AuthAll = true)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.UseRouting()
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Key_middleware_with_AuthAll_guards_an_endpoint_carrying_no_metadata()
	{
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddKey(breakOnFailedAuth: true, authAll: true)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.MapGet("/open")
			.UseEndpoints()
			.StartAsync();

		var unauthenticated = await pipeline.Client.Get("/open");
		var authenticated = await pipeline.Client.Get("/open", key: AuthPipeline.ValidKey);

		unauthenticated.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		authenticated.StatusCode.ShouldBe(HttpStatusCode.OK);
	}
}
