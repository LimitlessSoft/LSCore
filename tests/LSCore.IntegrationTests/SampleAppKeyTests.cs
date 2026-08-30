using System.Net;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// <c>src/SampleApps/AuthKey/Sample.AuthKey.Api</c>, which still uses the deprecated
/// <c>ValidKeys</c> configuration rather than a provider.
/// </summary>
public class SampleAppKeyTests(AuthKeySampleApp app) : IClassFixture<AuthKeySampleApp>
{
	private const string ValidKey = "ThisIsFirstValidKey";

	private readonly HttpClient _client = app.CreateClient();

	[Fact]
	public async Task Guarded_endpoint_accepts_a_configured_key()
	{
		var response = await _client.Get("/products-auth", key: ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Guarded_endpoint_answers_an_unknown_key_with_401()
	{
		var response = await _client.Get("/products-auth", key: "ThisIsNotAValidKey");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Guarded_endpoint_without_a_key_is_401()
	{
		var response = await _client.Get("/products-auth");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Unguarded_endpoint_needs_no_key()
	{
		var response = await _client.Get("/products");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}
}

/// <summary>
/// <c>src/SampleApps/AuthKey/Sample.AuthKeyProvider.Api</c>, whose provider accepts every key --
/// so what is left to prove is that a missing header never reaches the provider at all.
/// </summary>
public class SampleAppKeyProviderTests(AuthKeyProviderSampleApp app)
	: IClassFixture<AuthKeyProviderSampleApp>
{
	private readonly HttpClient _client = app.CreateClient();

	[Fact]
	public async Task Guarded_endpoint_accepts_whatever_the_provider_accepts()
	{
		var response = await _client.Get("/products-auth", key: "any-key-at-all");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Guarded_endpoint_without_a_key_is_401_without_consulting_the_provider()
	{
		var response = await _client.Get("/products-auth");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}
}

/// <summary>
/// <c>src/SampleApps/AuthCombined/Sample.AuthCombined.Api</c>: key and JWT on one pipeline. The
/// sample turns <c>BreakOnFailedAuth</c> off on the key configuration, which is what lets a
/// bearer-only request past the key middleware.
/// </summary>
public class SampleAppCombinedTests(AuthCombinedSampleApp app)
	: IClassFixture<AuthCombinedSampleApp>
{
	private const string ValidKey = "ThisIsFirstValidKey";

	private readonly HttpClient _client = app.CreateClient();

	private async Task<string> Login()
	{
		var response = await _client.PostJson(
			"/login",
			new { Username = "FirstUser", Password = "SomePassword" }
		);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return (await response.Json()).GetProperty("accessToken").GetString()!;
	}

	[Fact]
	public async Task Guarded_endpoint_accepts_a_key_alone()
	{
		var response = await _client.Get("/users-auth", key: ValidKey);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Guarded_endpoint_accepts_a_bearer_token_alone()
	{
		var response = await _client.Get("/users-auth", bearer: await Login());

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Guarded_endpoint_accepts_a_bearer_token_presented_with_an_invalid_key()
	{
		var response = await _client.Get("/users-auth", bearer: await Login(), key: "nope");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Guarded_endpoint_with_neither_credential_is_401()
	{
		var response = await _client.Get("/users-auth");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Guarded_endpoint_with_only_an_invalid_key_is_401()
	{
		var response = await _client.Get("/users-auth", key: "nope");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}
}
