using System.Net;
using LSCore.Auth.Contracts;
using LSCore.Auth.Key.DependencyInjection;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// Key auth and JWT auth are separate middleware sharing one <c>IsAuthenticated</c> flag, and they
/// compose in ways neither module can see on its own.
/// </summary>
public class KeyAndJwtCompositionTests
{
	private static MiddlewarePipelineBuilder Composed(
		bool breakOnFailedAuth = false,
		FakeAuthKeyProvider? provider = null
	) =>
		new MiddlewarePipelineBuilder()
			.AddUserPass()
			.AddKey(breakOnFailedAuth, provider: provider)
			.AddRole()
			.AddPermission();

	[Fact]
	public async Task Valid_key_satisfies_the_userpass_middleware_without_a_jwt()
	{
		// The key middleware assigns an authenticated principal, and that is the only thing the
		// userpass middleware checks -- so a key gets through an endpoint marked [LSCoreAuth].
		await using var pipeline = await Composed()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", AuthPipeline.WriteAuthContext, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", key: AuthPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		// The auth context stays empty: it is filled in from JWT claims only, so a key-authenticated
		// request reaches the endpoint with no identifier to attribute the call to.
		(await response.Body()).ShouldBe("-/-");
	}

	[Fact]
	public async Task Valid_jwt_alone_is_rejected_when_the_key_middleware_breaks_on_failure()
	{
		// The key middleware runs before UseAuthentication, so it cannot see the bearer token yet
		// and rejects the request for having no key. This is why the AuthCombined sample turns
		// BreakOnFailedAuth off on the key configuration.
		await using var pipeline = await Composed(breakOnFailedAuth: true)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", bearer: AuthPipeline.AccessToken());

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Valid_jwt_short_circuits_the_key_middleware_when_authentication_ran_first()
	{
		var provider = new FakeAuthKeyProvider(AuthPipeline.ValidKey);

		await using var pipeline = await Composed(breakOnFailedAuth: true, provider: provider)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseAuthentication())
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", AuthPipeline.WriteAuthContext, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", bearer: AuthPipeline.AccessToken());

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe($"{AuthPipeline.Admin}/User");
		provider.CallCount.ShouldBe(0);
	}

	[Fact]
	public async Task Neither_credential_is_answered_with_401()
	{
		await using var pipeline = await Composed()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Both_credentials_leave_the_jwt_identity_on_the_request()
	{
		// The key middleware authenticates first, but UseAuthentication overwrites the principal
		// with the one the bearer token yields -- so the user, not the key, is what the endpoint
		// and everything downstream of it sees.
		var provider = new FakeAuthKeyProvider(AuthPipeline.ValidKey);

		await using var pipeline = await Composed(provider: provider)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", AuthPipeline.WriteAuthContext, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get(
			"/guarded",
			bearer: AuthPipeline.AccessToken(),
			key: AuthPipeline.ValidKey
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe($"{AuthPipeline.Admin}/User");
		provider.CallCount.ShouldBe(1);
	}

	[Fact]
	public async Task Key_authenticated_request_is_rejected_by_the_role_middleware()
	{
		// Documents a wart. Both the role and the permission middleware carry a branch that waves
		// key-authenticated callers through, but nothing in LSCore ever assigns
		// LSCoreAuthEntityType.Key -- the key middleware sets the principal and never touches the
		// auth context. The branch is unreachable, and a key that got past [LSCoreAuth] is
		// answered with a 401 on any role- or permission-guarded endpoint.
		await using var pipeline = await Composed()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", key: AuthPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Key_authenticated_request_is_rejected_by_the_permission_middleware()
	{
		await using var pipeline = await Composed()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Permission(true, TestPermission.Read))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", key: AuthPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Key_typed_auth_context_does_bypass_role_and_permission_checks()
	{
		// The other half of the wart above: the bypass works exactly as intended once something
		// sets Type = Key, which is what an application has to do for itself today.
		await using var pipeline = await Composed()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(
				async (context, next) =>
				{
					var authContext = context.RequestServices.GetRequiredService<
						LSCoreAuthContextEntity<string>
					>();
					if (context.User.Identity?.AuthenticationType == "ApiKey")
						authContext.Type = LSCoreAuthEntityType.Key;
					await next(context);
				}
			)
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.MapGet(
				"/guarded",
				null,
				AuthEndpointMetadata.Role(TestRole.Admin),
				AuthEndpointMetadata.Permission(true, TestPermission.Write)
			)
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", key: AuthPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Invalid_key_falls_through_to_the_jwt_when_the_key_middleware_does_not_break()
	{
		await using var pipeline = await Composed()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/guarded", AuthPipeline.WriteAuthContext, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get(
			"/guarded",
			bearer: AuthPipeline.AccessToken(AuthPipeline.Reader),
			key: "not-a-key"
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe($"{AuthPipeline.Reader}/User");
	}
}
