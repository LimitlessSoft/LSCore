using System.Net;
using LSCore.Auth.Key.Contracts;
using LSCore.Auth.Key.DependencyInjection;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using LSCore.TestKit.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// What a half-registered LSCore application does. Some of these are caught at startup now; the
/// rest only surface on the first request that needs the missing service, which is what the 500s
/// below pin.
/// </summary>
public class StartupConfigurationTests
{
	[Fact]
	public async Task Security_key_shorter_than_128_bits_is_rejected_at_startup()
	{
		// Regression guard: this used to build and start happily, then fail with IDX10653 on the
		// first login attempt in production.
		var exception = await Should.ThrowAsync<ArgumentException>(() =>
			new MiddlewarePipelineBuilder()
				.AddUserPass(configuration => configuration.SecurityKey = "too-short")
				.StartAsync()
		);

		exception.Message.ShouldContain("SecurityKey");
		exception.Message.ShouldContain("128 bits");
	}

	[Fact]
	public async Task Empty_issuer_is_rejected_at_startup()
	{
		var exception = await Should.ThrowAsync<ArgumentException>(() =>
			new MiddlewarePipelineBuilder()
				.AddUserPass(configuration => configuration.Issuer = "")
				.StartAsync()
		);

		exception.Message.ShouldContain("Issuer");
	}

	[Fact]
	public async Task Empty_audience_is_rejected_at_startup()
	{
		var exception = await Should.ThrowAsync<ArgumentException>(() =>
			new MiddlewarePipelineBuilder()
				.AddUserPass(configuration => configuration.Audience = "")
				.StartAsync()
		);

		exception.Message.ShouldContain("Audience");
	}

	[Fact]
	public async Task Key_middleware_without_a_registered_provider_names_the_call_to_make()
	{
		// Regression guard: the middleware used to dereference the missing provider and fail with
		// a bare NullReferenceException.
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services => services.AddSingleton(new LSCoreAuthKeyConfiguration()))
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
			pipeline.Client.Get("/guarded", key: "some-key")
		);

		exception.Message.ShouldContain("AddLSCoreAuthKey");
	}

	[Fact]
	public async Task Key_middleware_without_AddLSCoreAuthKey_refuses_to_start()
	{
		// Better than the 500-per-request it might have been: the key configuration is a
		// constructor dependency of the middleware, so the pipeline cannot be built at all and the
		// application fails to start.
		var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
			new MiddlewarePipelineBuilder()
				.Use(app => app.UseLSCoreExceptionsHandler())
				.UseRouting()
				.Use(app => app.UseLSCoreAuthKey())
				.MapGet("/guarded", null, AuthEndpointMetadata.Auth())
				.UseEndpoints()
				.StartAsync()
		);

		exception.Message.ShouldContain(nameof(LSCoreAuthKeyConfiguration));
	}

	[Fact]
	public async Task Permission_middleware_without_AddLSCoreAuthUserPass_is_a_500()
	{
		// AddLSCoreAuthUserPass is what registers the scoped LSCoreAuthContextEntity, so a
		// permission-only registration compiles, starts, and fails on the first guarded request.
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddPermission()
			.ConfigureBuilder(builder => builder.Logging.AddProvider(logs))
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Permission(true, TestPermission.Read))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		logs.For<LSCoreExceptionsHandleMiddleware>()
			.Last()
			.Exception.ShouldBeOfType<InvalidOperationException>()
			.Message.ShouldContain("LSCoreAuthContextEntity");
	}

	[Fact]
	public async Task Role_middleware_without_AddLSCoreAuthRole_is_a_500()
	{
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddUserPass()
			.ConfigureBuilder(builder => builder.Logging.AddProvider(logs))
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthRole<string, TestRole>())
			.MapGet("/guarded", null, AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get("/guarded", bearer: AuthPipeline.AccessToken());

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		logs.For<LSCoreExceptionsHandleMiddleware>()
			.Last()
			.Exception.ShouldBeOfType<InvalidOperationException>()
			.Message.ShouldContain("ILSCoreAuthRoleManager");
	}
}
