using System.Net;
using System.Net.Http.Headers;
using LSCore.Auth.Contracts;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Auth.UserPass.Domain;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

/// <summary>
/// End-to-end checks over the real registration: <c>AddLSCoreAuthUserPass</c> plus
/// <c>UseLSCoreAuthUserPass</c>, with tokens presented as bearer credentials the way a client
/// would. These are the tests that exercise the JwtBearer handler and the token-type event
/// together, which the unit-level suites cannot.
/// </summary>
public class PipelineTests
{
	private readonly LSCoreAuthUserPassConfiguration _configuration = Fixtures.Configuration(x =>
		x.AuthAll = true
	);

	[Fact]
	public async Task A_valid_access_token_reaches_the_endpoint_with_the_context_populated()
	{
		var jwt = Issue();

		var (status, context) = await GetAsync(jwt.AccessToken);

		status.ShouldBe(HttpStatusCode.OK);
		context.ShouldNotBeNull().Identifier.ShouldBe(Fixtures.Identifier);
		context.Type.ShouldBe(LSCoreAuthEntityType.User);
	}

	/// <summary>
	/// The headline guarantee of the module: a refresh token is not a bearer credential. It lives
	/// for days rather than minutes, so accepting it here would turn every leaked refresh token
	/// into a long-lived API key.
	/// </summary>
	[Fact]
	public async Task A_refresh_token_is_rejected_as_a_bearer_credential()
	{
		var jwt = Issue();

		var (status, _) = await GetAsync(jwt.RefreshToken);

		status.ShouldBe(HttpStatusCode.Unauthorized);
	}

	/// <summary>
	/// The audience is not the only thing keeping a refresh token out: a token minted for the
	/// access audience but marked as a refresh token is refused by the token-type event as well.
	/// </summary>
	[Fact]
	public async Task A_token_marked_as_a_refresh_token_is_rejected_even_on_the_access_audience()
	{
		var token = JwtTestTokens.Create(Fixtures.Claims(LSCoreAuthTokenTypes.Refresh));

		var (status, _) = await GetAsync(token);

		status.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task A_token_without_a_token_type_claim_is_rejected()
	{
		var claims = Fixtures
			.Claims()
			.Where(claim => claim.Type != LSCoreAuthClaims.TokenType)
			.ToArray();

		var (status, _) = await GetAsync(JwtTestTokens.Create(claims));

		status.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task A_request_without_a_token_is_rejected()
	{
		var (status, _) = await GetAsync(null);

		status.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task A_token_signed_with_a_different_key_is_rejected()
	{
		var token = JwtTestTokens.Create(Fixtures.Claims(), securityKey: Fixtures.OtherSecurityKey);

		var (status, _) = await GetAsync(token);

		status.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task An_expired_token_is_rejected()
	{
		var token = JwtTestTokens.Create(Fixtures.Claims(), expires: DateTime.UtcNow.AddHours(-1));

		var (status, _) = await GetAsync(token);

		status.ShouldBe(HttpStatusCode.Unauthorized);
	}

	/// <summary>
	/// <c>UseLSCoreAuthUserPass</c> runs <c>UseAuthentication()</c> before its own middleware. If
	/// the order were reversed, <c>context.User</c> would still be anonymous when the middleware
	/// read it: every guarded request would 401 and the auth context would never be populated. The
	/// populated context in the passing case above is the proof, so this asserts the other half --
	/// that the middleware really does depend on the handler having run.
	/// </summary>
	[Fact]
	public async Task The_auth_context_stays_empty_when_authentication_runs_after_the_middleware()
	{
		var jwt = Issue();
		LSCoreAuthContextEntity<long>? captured = null;

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureBuilder(builder =>
				builder.AddLSCoreAuthUserPass<
					long,
					LSCoreAuthUserPassManager<long>,
					FakeUserPassRepository<long>
				>(Fixtures.Configuration())
			)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseMiddleware<LSCoreAuthUserPassMiddleware<long>>())
			.Use(app => app.UseAuthentication())
			.MapGet(
				"/test",
				context =>
				{
					captured = context.RequestServices.GetRequiredService<
						LSCoreAuthContextEntity<long>
					>();
					return context.Response.WriteAsync("ok");
				}
			)
			.UseEndpoints()
			.StartAsync();

		pipeline.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
			"Bearer",
			jwt.AccessToken
		);
		await pipeline.Client.GetAsync("/test", TestContext.Current.CancellationToken);

		captured.ShouldNotBeNull().NotAuthenticated.ShouldBeTrue();
	}

	private LSCoreJwt Issue() =>
		Fixtures
			.Manager(Fixtures.Repository(), _configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

	private async Task<(HttpStatusCode Status, LSCoreAuthContextEntity<long>? Context)> GetAsync(
		string? token
	)
	{
		LSCoreAuthContextEntity<long>? captured = null;

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureBuilder(builder =>
				builder.AddLSCoreAuthUserPass<
					long,
					LSCoreAuthUserPassManager<long>,
					FakeUserPassRepository<long>
				>(_configuration)
			)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<long>())
			.MapGet(
				"/test",
				context =>
				{
					captured = context.RequestServices.GetRequiredService<
						LSCoreAuthContextEntity<long>
					>();
					return context.Response.WriteAsync("ok");
				}
			)
			.UseEndpoints()
			.StartAsync();

		if (token != null)
			pipeline.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
				"Bearer",
				token
			);

		var response = await pipeline.Client.GetAsync("/test");
		return (response.StatusCode, captured);
	}
}
