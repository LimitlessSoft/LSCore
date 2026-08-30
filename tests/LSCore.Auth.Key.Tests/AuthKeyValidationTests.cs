using System.Net;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Key.Tests;

public class AuthKeyValidationTests
{
	[Fact]
	public async Task Invoke_replaces_the_principal_with_an_ApiKey_identity_for_a_valid_key()
	{
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey),
				handler: capture.Handle
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		capture.User!.Identity!.IsAuthenticated.ShouldBeTrue();
		capture.User.Identity.AuthenticationType.ShouldBe("ApiKey");
	}

	[Fact]
	public async Task Invoke_produces_an_identity_that_carries_no_claims()
	{
		// Nothing downstream can tell which key authenticated the request: the identity has no
		// name and no claims at all, so key-level authorization or auditing is not possible here.
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey),
				handler: capture.Handle
			)
			.StartAsync();

		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		capture.User!.Claims.ShouldBeEmpty();
		capture.User.Identities.Count().ShouldBe(1);
		capture.User.Identity!.Name.ShouldBeNull();
	}

	[Fact]
	public async Task Invoke_throws_unauthenticated_for_an_invalid_key_when_BreakOnFailedAuth_is_true()
	{
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey)
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("wrong-key");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Invoke_continues_unauthenticated_for_an_invalid_key_when_BreakOnFailedAuth_is_false()
	{
		// BreakOnFailedAuth = false means a bad key is not an error: the request reaches the
		// endpoint, just without an authenticated principal. Anything relying on the middleware
		// to reject callers must check the principal itself.
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true, breakOnFailedAuth: false),
				new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey),
				handler: capture.Handle
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("wrong-key");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		capture.Reached.ShouldBeTrue();
		capture.User!.Identity!.IsAuthenticated.ShouldBeFalse();
		capture.User.Identity.AuthenticationType.ShouldBeNull();
	}

	[Fact]
	public async Task Invoke_calls_the_provider_exactly_once_per_request()
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), provider)
			.StartAsync();

		await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		provider.CallCount.ShouldBe(1);
		provider.ReceivedKeys.ShouldBe([AuthKeyTestPipeline.ValidKey]);
	}

	[Fact]
	public async Task Invoke_passes_the_header_value_to_the_provider_verbatim()
	{
		// The middleware never normalizes the key, so case sensitivity is entirely the provider's
		// decision. FakeAuthKeyProvider uses the default ordinal HashSet comparer and rejects it.
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), provider)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("VALID-KEY");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		provider.ReceivedKeys.ShouldBe(["VALID-KEY"]);
	}

	[Fact]
	public async Task Invoke_propagates_a_provider_exception_to_the_exceptions_middleware()
	{
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), new ThrowingAuthKeyProvider())
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}

	[Fact]
	public async Task Invoke_does_not_swallow_a_provider_exception_when_BreakOnFailedAuth_is_false()
	{
		// A throwing provider is a fault, not a failed authentication -- BreakOnFailedAuth has no
		// say in it.
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true, breakOnFailedAuth: false),
				new ThrowingAuthKeyProvider()
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}
}
