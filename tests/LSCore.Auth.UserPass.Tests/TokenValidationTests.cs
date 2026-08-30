using System.IdentityModel.Tokens.Jwt;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.UserPass.Contracts;
using LSCore.TestKit.Auth;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class TokenValidationTests
{
	[Fact]
	public void An_issued_access_token_validates_against_the_configured_parameters()
	{
		var configuration = Fixtures.Configuration();
		var jwt = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		var principal = Fixtures.ValidateAsAccessToken(jwt.AccessToken, configuration);

		principal.FindFirst(LSCoreAuthClaims.Identifier)?.Value.ShouldBe("42");
	}

	/// <summary>
	/// The refresh token must not work as a bearer credential. It outlives the access token by
	/// days, so if the API accepted it, a leaked refresh token would be a long-lived API key.
	/// The differing audience is what rejects it here; the bearer handler additionally checks the
	/// token-type claim (see <c>PipelineTests</c>).
	/// </summary>
	[Fact]
	public void A_refresh_token_is_not_accepted_by_the_access_token_parameters()
	{
		var configuration = Fixtures.Configuration();
		var jwt = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		Should.Throw<SecurityTokenInvalidAudienceException>(() =>
			Fixtures.ValidateAsAccessToken(jwt.RefreshToken, configuration)
		);
	}

	/// <summary>And the mirror image: an access token cannot be exchanged for a new pair.</summary>
	[Fact]
	public void An_access_token_is_not_accepted_by_the_refresh_token_parameters()
	{
		var configuration = Fixtures.Configuration();
		var jwt = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		Should.Throw<SecurityTokenInvalidAudienceException>(() =>
			new JwtSecurityTokenHandler().ValidateToken(
				jwt.AccessToken,
				LSCoreAuthUserPassTokenValidation.CreateRefreshTokenParameters(configuration),
				out _
			)
		);
	}

	[Fact]
	public void A_token_from_another_issuer_is_rejected()
	{
		var token = JwtTestTokens.Create(Fixtures.Claims(), issuer: "some-other-issuer");

		Should.Throw<SecurityTokenInvalidIssuerException>(() =>
			Fixtures.ValidateAsAccessToken(token, Fixtures.Configuration())
		);
	}

	[Fact]
	public void A_token_for_another_audience_is_rejected()
	{
		var token = JwtTestTokens.Create(Fixtures.Claims(), audience: "some-other-audience");

		Should.Throw<SecurityTokenInvalidAudienceException>(() =>
			Fixtures.ValidateAsAccessToken(token, Fixtures.Configuration())
		);
	}

	[Fact]
	public void An_expired_token_is_rejected()
	{
		var configuration = Fixtures.Configuration(x => x.TokenSkew = TimeSpan.Zero);
		var token = JwtTestTokens.Create(
			Fixtures.Claims(),
			expires: DateTime.UtcNow.AddMinutes(-1)
		);

		Should.Throw<SecurityTokenExpiredException>(() =>
			Fixtures.ValidateAsAccessToken(token, configuration)
		);
	}

	/// <summary>
	/// The clock skew is a deliberate grace window for machines whose clocks disagree. It also
	/// means a token stays usable for <c>TokenSkew</c> past its stated expiry, which is worth
	/// stating explicitly rather than discovering in production.
	/// </summary>
	[Fact]
	public void A_token_expired_by_less_than_the_skew_is_still_accepted()
	{
		var configuration = Fixtures.Configuration(x => x.TokenSkew = TimeSpan.FromMinutes(5));
		var token = JwtTestTokens.Create(
			Fixtures.Claims(),
			expires: DateTime.UtcNow.AddMinutes(-1)
		);

		Should.NotThrow(() => Fixtures.ValidateAsAccessToken(token, configuration));
	}

	[Fact]
	public void A_token_expired_by_more_than_the_skew_is_rejected()
	{
		var configuration = Fixtures.Configuration(x => x.TokenSkew = TimeSpan.FromMinutes(5));
		var token = JwtTestTokens.Create(
			Fixtures.Claims(),
			expires: DateTime.UtcNow.AddMinutes(-10)
		);

		Should.Throw<SecurityTokenExpiredException>(() =>
			Fixtures.ValidateAsAccessToken(token, configuration)
		);
	}

	[Fact]
	public void A_zero_skew_rejects_a_token_the_default_skew_would_accept()
	{
		var token = JwtTestTokens.Create(
			Fixtures.Claims(),
			expires: DateTime.UtcNow.AddMinutes(-1)
		);

		Should.NotThrow(() => Fixtures.ValidateAsAccessToken(token, Fixtures.Configuration()));
		Should.Throw<SecurityTokenExpiredException>(() =>
			Fixtures.ValidateAsAccessToken(
				token,
				Fixtures.Configuration(x => x.TokenSkew = TimeSpan.Zero)
			)
		);
	}

	/// <summary>
	/// <c>RequireExpirationTime</c> is what stops a token without an <c>exp</c> from being valid
	/// forever. Turning it off would make any leaked token permanent.
	/// </summary>
	[Fact]
	public void A_token_without_an_expiry_is_rejected()
	{
		Should.Throw<SecurityTokenNoExpirationException>(() =>
			Fixtures.ValidateAsAccessToken(Fixtures.TokenWithoutExpiry(), Fixtures.Configuration())
		);
	}

	[Fact]
	public void The_default_token_skew_is_five_minutes() =>
		Fixtures.Configuration().TokenSkew.ShouldBe(TimeSpan.FromMinutes(5));
}
