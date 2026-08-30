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

namespace LSCore.Auth.Key.Tests;

public class AuthKeyGatingTests
{
	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, true, true)]
	[InlineData(true, false, true)]
	[InlineData(true, true, true)]
	public async Task Invoke_verifies_only_when_AuthAll_is_set_or_the_endpoint_is_attributed(
		bool authAll,
		bool endpointIsAttributed,
		bool keyRequired
	)
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll),
				provider,
				endpointIsAttributed ? [AuthEndpointMetadata.Auth()] : []
			)
			.StartAsync();

		var response = await pipeline.Client.Get();

		response.StatusCode.ShouldBe(keyRequired ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);
	}

	[Fact]
	public async Task Invoke_does_not_touch_the_provider_when_no_verification_is_required()
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(), provider)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.CallCount.ShouldBe(0);
	}

	[Fact]
	public async Task Invoke_verifies_for_a_subclass_of_LSCoreAuthAttribute()
	{
		// GetMetadata<LSCoreAuthAttribute>() matches derived types, so [LSCoreAuthRole<T>] gates
		// the key middleware too even though it is a role attribute.
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(),
				provider,
				[AuthEndpointMetadata.Role(TestRole.Admin)]
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.CallCount.ShouldBe(1);
	}

	[Fact]
	public async Task Invoke_passes_through_when_no_endpoint_matched_and_AuthAll_is_false()
	{
		// A request that matches nothing -- a 404, a static file -- carries no metadata, so it is
		// never verified. The endpoint middleware still turns it into a 404.
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(), provider, [AuthEndpointMetadata.Auth()])
			.StartAsync();

		var response = await pipeline.Client.Get("/no-such-endpoint");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
		provider.CallCount.ShouldBe(0);
	}

	[Fact]
	public async Task Invoke_verifies_an_unmatched_request_when_AuthAll_is_true()
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), provider)
			.StartAsync();

		var response = await pipeline.Client.Get("/no-such-endpoint");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Invoke_leaves_an_attributed_endpoint_unguarded_when_registered_before_routing()
	{
		// Documenting a foot-gun, not a desired behaviour: before UseRouting there is no matched
		// endpoint, so GetEndpoint() is null and [LSCoreAuth] is silently invisible. Ordering the
		// middleware wrong disables key auth for the whole app without any error.
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddSingleton(AuthKeyTestPipeline.Configuration());
				services.AddSingleton<ILSCoreAuthKeyProvider>(provider);
			})
			.Use(app => app.UseLSCoreExceptionsHandler())
			.Use(app => app.UseLSCoreAuthKey())
			.UseRouting()
			.MapGet(AuthKeyTestPipeline.Path, metadata: AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get();

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.CallCount.ShouldBe(0);
	}
}
