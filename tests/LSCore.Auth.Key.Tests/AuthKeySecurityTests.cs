using System.Net;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Logging;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Key.Tests;

public class AuthKeySecurityTests
{
	private const string SecretKey = "super-secret-key";

	[Theory]
	[InlineData(SecretKey)]
	[InlineData("wrong-secret-key")]
	public async Task Invoke_never_writes_the_key_to_the_response_or_the_log(string key)
	{
		var capturing = new CapturingLoggerProvider();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				new FakeAuthKeyProvider(SecretKey),
				configureBuilder: builder => builder.Logging.AddProvider(capturing)
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(key);

		var body = await response.ReadBody();
		body.ShouldNotContain(key);
		capturing.Entries.ShouldAllBe(x => !x.Message.Contains(key));
	}

	[Fact]
	public async Task Invoke_does_not_leak_the_key_when_the_provider_throws()
	{
		// The 500 path is the one that actually logs, so it is the one that could leak the key.
		var capturing = new CapturingLoggerProvider();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				new ThrowingAuthKeyProvider(),
				configureBuilder: builder => builder.Logging.AddProvider(capturing)
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(SecretKey);

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		capturing.AtLeast(LogLevel.Error).ShouldNotBeEmpty();
		capturing.Entries.ShouldAllBe(x =>
			!x.Message.Contains(SecretKey)
			&& !(x.Exception != null && x.Exception.ToString().Contains(SecretKey))
		);
	}

	[Fact]
	public async Task Invoke_returns_a_body_carrying_nothing_but_the_exception_type_for_a_rejected_key()
	{
		// LSCoreUnauthenticatedException is thrown without a message, so the 401 body is the
		// runtime's default text. It names the exception type -- generic, but it does tell a
		// caller which middleware rejected it.
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				new FakeAuthKeyProvider(SecretKey)
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("wrong-secret-key");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		var body = await response.ReadBody();
		body.ShouldBe(
			"Exception of type 'LSCore.Exceptions.LSCoreUnauthenticatedException' was thrown."
		);
		body.ShouldNotContain("wrong-secret-key");
	}

	[Fact]
	public async Task Invoke_leaves_no_partially_authenticated_principal_for_a_rejected_key()
	{
		// With BreakOnFailedAuth = false a rejected caller still reaches the endpoint, so the
		// principal must carry nothing that could be mistaken for a successful key auth.
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true, breakOnFailedAuth: false),
				new FakeAuthKeyProvider(SecretKey),
				handler: capture.Handle
			)
			.StartAsync();

		await pipeline.Client.GetWithKey("wrong-secret-key");

		capture.User!.Identity!.IsAuthenticated.ShouldBeFalse();
		capture.User.Identity.AuthenticationType.ShouldNotBe("ApiKey");
		capture.User.Claims.ShouldBeEmpty();
	}

	[Fact]
	public async Task Invoke_compares_keys_by_equality_rather_than_in_constant_time()
	{
		// Documenting a property, not asserting a timing bound: both validation paths end in an
		// ordinal comparison (HashSet.Contains for ValidKeys, whatever the provider does
		// otherwise), which short-circuits on the first differing character. A deployment where
		// key-guessing by timing is in the threat model needs a constant-time provider.
		var provider = new FakeAuthKeyProvider(SecretKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), provider)
			.StartAsync();

		var almost = await pipeline.Client.GetWithKey(SecretKey[..^1] + "X");
		var nothingAlike = await pipeline.Client.GetWithKey("z");

		almost.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		nothingAlike.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		provider.ReceivedKeys.Count.ShouldBe(2);
	}
}
