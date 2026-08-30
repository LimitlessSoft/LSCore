using System.Net;
using LSCore.Auth.Key.Contracts;
using LSCore.TestKit.Auth;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Key.Tests;

public class AuthKeyMissingKeyTests
{
	[Fact]
	public void KeyCustomHeader_is_the_published_header_name()
	{
		// A public contract: every consumer sends this header, so the literal is pinned.
		LSCoreAuthKeyHeaders.KeyCustomHeader.ShouldBe("X-LS-Key");
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t")]
	public async Task Invoke_throws_unauthenticated_when_the_key_is_absent_or_blank(string? key)
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), provider)
			.StartAsync();

		var response =
			key == null ? await pipeline.Client.Get() : await pipeline.Client.GetWithKey(key);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		provider.CallCount.ShouldBe(0);
	}

	[Fact]
	public async Task Invoke_continues_without_consulting_the_provider_when_the_key_is_missing_and_BreakOnFailedAuth_is_false()
	{
		// The middleware returns before reaching the provider, so a provider that dereferences
		// its argument without a null check is never handed a null key.
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true, breakOnFailedAuth: false),
				new NullUnsafeAuthKeyProvider(AuthKeyTestPipeline.ValidKey),
				handler: capture.Handle
			)
			.StartAsync();

		var response = await pipeline.Client.Get();

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		capture.User!.Identity!.IsAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public async Task Invoke_continues_when_the_key_is_blank_and_BreakOnFailedAuth_is_false()
	{
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true, breakOnFailedAuth: false),
				new NullUnsafeAuthKeyProvider(AuthKeyTestPipeline.ValidKey)
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("   ");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Invoke_matches_the_header_name_case_insensitively()
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), provider)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(
			AuthKeyTestPipeline.ValidKey,
			headerName: "x-ls-key"
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.ReceivedKeys.ShouldBe([AuthKeyTestPipeline.ValidKey]);
	}

	[Fact]
	public async Task Invoke_takes_the_first_value_when_the_key_header_is_sent_twice()
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(AuthKeyTestPipeline.Configuration(authAll: true), provider)
			.StartAsync();

		var request = new HttpRequestMessage(HttpMethod.Get, AuthKeyTestPipeline.Path);
		request.Headers.TryAddWithoutValidation(
			LSCoreAuthKeyHeaders.KeyCustomHeader,
			AuthKeyTestPipeline.ValidKey
		);
		request.Headers.TryAddWithoutValidation(LSCoreAuthKeyHeaders.KeyCustomHeader, "second-key");

		var response = await pipeline.Client.SendAsync(request, AuthKeyTestPipeline.Token);

		// FirstOrDefault() wins: a caller cannot smuggle a second key past the first one.
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.ReceivedKeys.ShouldBe([AuthKeyTestPipeline.ValidKey]);
	}
}
