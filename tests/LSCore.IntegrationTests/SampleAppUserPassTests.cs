using System.Net;
using System.Text.Json;
using LSCore.Auth.Contracts.Constants;
using LSCore.TestKit.Auth;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// The full login flow of <c>src/SampleApps/AuthPassword/Sample.AuthUserPass.Api</c>, hosted as
/// written. The sample keeps its users in a static list, so the tests in this class log in freshly
/// and rely on xUnit running a class's tests one at a time.
/// </summary>
public class SampleAppUserPassTests(AuthUserPassSampleApp app)
	: IClassFixture<AuthUserPassSampleApp>
{
	private const string Username = "FirstUser";
	private const string Password = "SomePassword";

	private readonly HttpClient _client = app.CreateClient();

	private async Task<JsonElement> Login(string username = Username, string password = Password)
	{
		var response = await _client.PostJson(
			"/login",
			new { Username = username, Password = password }
		);
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return await response.Json();
	}

	[Fact]
	public async Task Login_with_correct_credentials_returns_both_tokens()
	{
		var tokens = await Login();

		var access = tokens.GetProperty("accessToken").GetString().ShouldNotBeNull();
		var refresh = tokens.GetProperty("refreshToken").GetString().ShouldNotBeNull();
		access.ShouldNotBe(refresh);

		JwtTestTokens
			.Read(access)
			.Claims.ShouldContain(x =>
				x.Type == LSCoreAuthClaims.TokenType && x.Value == LSCoreAuthTokenTypes.Access
			);
		JwtTestTokens
			.Read(refresh)
			.Claims.ShouldContain(x =>
				x.Type == LSCoreAuthClaims.TokenType && x.Value == LSCoreAuthTokenTypes.Refresh
			);
	}

	[Fact]
	public async Task Guarded_endpoint_accepts_the_access_token()
	{
		var tokens = await Login();

		var response = await _client.Get(
			"/users-auth",
			bearer: tokens.GetProperty("accessToken").GetString()
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe("Here is some auth data");
	}

	[Fact]
	public async Task Guarded_endpoint_without_a_token_is_401()
	{
		var response = await _client.Get("/users-auth");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Guarded_endpoint_with_a_garbage_token_is_401()
	{
		var response = await _client.Get("/users-auth", bearer: "not.a.jwt");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Unguarded_endpoint_needs_no_token()
	{
		var response = await _client.Get("/users");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Refresh_token_is_not_accepted_as_a_bearer_credential()
	{
		// Regression guard. The refresh token is signed with the same key as the access token, so
		// what keeps it out of the Authorization header is its separate audience and its
		// ls:token_type claim -- both checked by the bearer handler.
		var tokens = await Login();

		var response = await _client.Get(
			"/users-auth",
			bearer: tokens.GetProperty("refreshToken").GetString()
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Login_with_a_wrong_password_and_login_as_an_unknown_user_are_indistinguishable()
	{
		var wrongPassword = await _client.PostJson(
			"/login",
			new { Username, Password = "definitely-not-it" }
		);
		var unknownUser = await _client.PostJson(
			"/login",
			new { Username = "NoSuchUser", Password }
		);

		wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
		unknownUser.StatusCode.ShouldBe(wrongPassword.StatusCode);
		(await unknownUser.Body()).ShouldBe(await wrongPassword.Body());
	}

	[Fact]
	public async Task Refresh_rotates_the_token_so_the_presented_one_stops_working()
	{
		var tokens = await Login();
		var refreshToken = tokens.GetProperty("refreshToken").GetString();

		var rotated = await _client.PostJson("/refresh", new { RefreshToken = refreshToken });
		var replayed = await _client.PostJson("/refresh", new { RefreshToken = refreshToken });

		rotated.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await rotated.Json()).GetProperty("refreshToken").GetString().ShouldNotBe(refreshToken);
		replayed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Access_token_is_not_accepted_by_the_refresh_endpoint()
	{
		var tokens = await Login();

		var response = await _client.PostJson(
			"/refresh",
			new { RefreshToken = tokens.GetProperty("accessToken").GetString() }
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Logout_revokes_the_refresh_token()
	{
		var tokens = await Login();
		var refreshToken = tokens.GetProperty("refreshToken").GetString();

		var logout = await _client.PostJson(
			"/logout",
			new { },
			bearer: tokens.GetProperty("accessToken").GetString()
		);
		var refresh = await _client.PostJson("/refresh", new { RefreshToken = refreshToken });

		logout.StatusCode.ShouldBe(HttpStatusCode.OK);
		refresh.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}
}
