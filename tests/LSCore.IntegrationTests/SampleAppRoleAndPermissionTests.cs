using System.Net;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// <c>src/SampleApps/AuthRole/Sample.AuthRole.Api</c>: the role middleware behind the userpass
/// one, over the sample's own three users.
/// </summary>
public class SampleAppRoleTests(AuthRoleSampleApp app) : IClassFixture<AuthRoleSampleApp>
{
	private const string Administrator = "SecondUser";
	private const string PlainUser = "FirstUser";
	private const string Password = "SomePassword";

	private readonly HttpClient _client = app.CreateClient();

	private async Task<string> Login(string username)
	{
		var response = await _client.PostJson("/login", new { Username = username, Password });
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return (await response.Json()).GetProperty("accessToken").GetString()!;
	}

	[Fact]
	public async Task Role_guarded_endpoint_accepts_the_matching_role()
	{
		var response = await _client.Get(
			"/users-auth-administrator-role",
			bearer: await Login(Administrator)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Role_guarded_endpoint_answers_a_different_role_with_403()
	{
		var response = await _client.Get(
			"/users-auth-administrator-role",
			bearer: await Login(PlainUser)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Role_guarded_endpoint_without_a_token_is_401()
	{
		var response = await _client.Get("/users-auth-administrator-role");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task Endpoint_asking_only_for_authentication_takes_any_role()
	{
		var response = await _client.Get("/users-auth-any-role", bearer: await Login(PlainUser));

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}
}

/// <summary>
/// <c>src/SampleApps/AuthPermission/Sample.AuthPermission.Api</c>, whose three endpoints cover
/// both <c>requireAll</c> modes and the case where nobody holds every permission asked for.
/// </summary>
public class SampleAppPermissionTests(AuthPermissionSampleApp app)
	: IClassFixture<AuthPermissionSampleApp>
{
	private const string Permitted = "FirstUser";
	private const string Unpermitted = "SecondUser";
	private const string Password = "SomePassword";

	private readonly HttpClient _client = app.CreateClient();

	private async Task<string> Login(string username)
	{
		var response = await _client.PostJson("/login", new { Username = username, Password });
		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		return (await response.Json()).GetProperty("accessToken").GetString()!;
	}

	[Fact]
	public async Task RequireAll_endpoint_accepts_a_user_holding_every_permission()
	{
		var response = await _client.Get(
			"/users-auth-all-permissions",
			bearer: await Login(Permitted)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task RequireAll_endpoint_answers_a_missing_permission_with_403()
	{
		var response = await _client.Get(
			"/users-auth-no-permission",
			bearer: await Login(Permitted)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Any_of_endpoint_accepts_a_user_holding_one_of_the_permissions()
	{
		var response = await _client.Get(
			"/users-auth-any-permission",
			bearer: await Login(Permitted)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Any_of_endpoint_answers_a_user_holding_none_of_them_with_403()
	{
		var response = await _client.Get(
			"/users-auth-any-permission",
			bearer: await Login(Unpermitted)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Permission_guarded_endpoint_without_a_token_is_401()
	{
		var response = await _client.Get("/users-auth-all-permissions");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}
}
