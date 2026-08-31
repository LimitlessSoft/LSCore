using System.Net;
using LSCore.Auth.Key.Contracts;
using LSCore.Auth.Key.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.Exceptions.Tests;

public class MiddlewareOrderingTests
{
	private static MiddlewarePipelineBuilder WithAuthKey(MiddlewarePipelineBuilder builder) =>
		builder.ConfigureServices(services =>
		{
			services.AddSingleton(new LSCoreAuthKeyConfiguration { AuthAll = true });
			services.AddSingleton<ILSCoreAuthKeyProvider>(new FakeAuthKeyProvider("valid-key"));
		});

	[Fact]
	public async Task UseLSCoreExceptionsHandler_registered_before_auth_turns_a_throw_into_401()
	{
		await using var pipeline = await WithAuthKey(new MiddlewarePipelineBuilder())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.MapGet("/guarded")
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/guarded");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task UseLSCoreExceptionsHandler_registered_after_auth_never_sees_the_exception()
	{
		// The ordering requirement is implicit today and this is the mistake a consumer is most
		// likely to make: the auth middleware throws before control ever reaches the handler, so
		// the exception escapes the pipeline unmapped instead of becoming a 401.
		await using var pipeline = await WithAuthKey(new MiddlewarePipelineBuilder())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet("/guarded")
			.UseEndpoints()
			.StartAsync();

		await Should.ThrowAsync<LSCoreUnauthenticatedException>(() =>
			pipeline.Client.GetAsync("/guarded")
		);
	}

	[Fact]
	public async Task UseLSCoreExceptionsHandler_registered_after_auth_still_maps_inner_throws()
	{
		await using var pipeline = await WithAuthKey(new MiddlewarePipelineBuilder())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet("/guarded", _ => throw new LSCoreNotFoundException("missing"))
			.UseEndpoints()
			.StartAsync();

		var request = new HttpRequestMessage(HttpMethod.Get, "/guarded");
		request.Headers.Add(LSCoreAuthKeyHeaders.KeyCustomHeader, "valid-key");

		var response = await pipeline.Client.SendAsync(request);

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
		(await response.Content.ReadAsStringAsync()).ShouldBe("missing");
	}

	[Fact]
	public async Task UseLSCoreExceptionsHandler_registered_outermost_maps_a_throw_from_the_endpoint()
	{
		await using var pipeline = await WithAuthKey(new MiddlewarePipelineBuilder())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthKey())
			.MapGet("/guarded", _ => throw new LSCoreBadRequestException("bad input"))
			.UseEndpoints()
			.StartAsync();

		var request = new HttpRequestMessage(HttpMethod.Get, "/guarded");
		request.Headers.Add(LSCoreAuthKeyHeaders.KeyCustomHeader, "valid-key");

		var response = await pipeline.Client.SendAsync(request);

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Content.ReadAsStringAsync()).ShouldBe("bad input");
	}

	[Fact]
	public async Task UseLSCoreExceptionsHandler_can_be_registered_more_than_once()
	{
		// Two handlers nest: the inner one maps the exception and returns normally, so the outer
		// one sees no exception at all and the response is written once.
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Throwing(new LSCoreForbiddenException("denied"))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
		(await response.Content.ReadAsStringAsync()).ShouldBe("denied");
	}
}
