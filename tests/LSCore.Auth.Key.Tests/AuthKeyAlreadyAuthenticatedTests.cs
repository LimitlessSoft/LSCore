using System.Net;
using System.Security.Claims;
using LSCore.TestKit.Auth;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Key.Tests;

public class AuthKeyAlreadyAuthenticatedTests
{
	[Fact]
	public async Task Invoke_short_circuits_when_the_request_is_already_authenticated()
	{
		// This is the JWT-then-key composition: whatever authenticated first wins, and the key
		// middleware neither demands a key nor overwrites the principal. It also means an
		// upstream middleware that authenticates wrongly disables key verification entirely.
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		var capture = new UserCapture();
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				provider,
				handler: capture.Handle,
				beforeAuth: context => context.User = new ClaimsPrincipal(new ClaimsIdentity("Jwt"))
			)
			.StartAsync();

		var response = await pipeline.Client.Get();

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.CallCount.ShouldBe(0);
		capture.User!.Identity!.AuthenticationType.ShouldBe("Jwt");
	}

	[Fact]
	public async Task Invoke_short_circuits_before_looking_at_the_key_header()
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				provider,
				beforeAuth: context => context.User = new ClaimsPrincipal(new ClaimsIdentity("Jwt"))
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey("nonsense");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.CallCount.ShouldBe(0);
	}

	[Fact]
	public async Task Invoke_verifies_when_the_principal_is_anonymous()
	{
		// A ClaimsIdentity without an authentication type is not authenticated, which is exactly
		// what an upstream authentication middleware leaves behind when it fails.
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				provider,
				beforeAuth: context => context.User = new ClaimsPrincipal(new ClaimsIdentity())
			)
			.StartAsync();

		var response = await pipeline.Client.GetWithKey(AuthKeyTestPipeline.ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		provider.CallCount.ShouldBe(1);
	}

	[Fact]
	public async Task Invoke_verifies_when_the_principal_has_claims_but_no_authentication_type()
	{
		var provider = new FakeAuthKeyProvider(AuthKeyTestPipeline.ValidKey);
		await using var pipeline = await AuthKeyTestPipeline
			.Build(
				AuthKeyTestPipeline.Configuration(authAll: true),
				provider,
				beforeAuth: context =>
					context.User = new ClaimsPrincipal(
						new ClaimsIdentity([new Claim(ClaimTypes.Name, "someone")])
					)
			)
			.StartAsync();

		var response = await pipeline.Client.Get();

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}
}
