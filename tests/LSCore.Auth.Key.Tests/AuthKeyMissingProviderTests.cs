using System.Net;
using LSCore.Auth.Key.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Key.Tests;

public class AuthKeyMissingProviderTests
{
	[Fact]
	public async Task Invoke_throws_a_configuration_error_when_no_provider_is_registered()
	{
		var middleware = new LSCoreAuthKeyMiddleware(
			_ => Task.CompletedTask,
			Substitute.For<ILogger<LSCoreAuthKeyMiddleware>>(),
			AuthKeyTestPipeline.Configuration(authAll: true)
		);
		var context = new DefaultHttpContext
		{
			RequestServices = new ServiceCollection().BuildServiceProvider(),
		};
		context.Request.Headers["X-LS-Key"] = AuthKeyTestPipeline.ValidKey;

		var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
			middleware.Invoke(context)
		);

		exception.Message.ShouldContain("ILSCoreAuthKeyProvider");
		exception.Message.ShouldContain("AddLSCoreAuthKey");
	}

	[Fact]
	public async Task Invoke_returns_500_when_no_provider_is_registered()
	{
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true))
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}

	[Fact]
	public async Task Invoke_does_not_need_a_provider_when_no_verification_is_required()
	{
		// The provider is resolved lazily, at the point it is used, so an app that only guards a
		// few endpoints is not broken everywhere by a missing registration.
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration())
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Invoke_does_not_need_a_provider_when_the_key_header_is_missing()
	{
		// The missing-key branch returns before the provider is resolved, so the caller still gets
		// a 401 rather than the configuration error.
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true))
			.StartAsync();

		var response = await pipeline.Client.Get();

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}
}
