using System.IdentityModel.Tokens.Jwt;
using LSCore.Auth.Contracts;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.UserPass.Contracts;
using LSCore.TestKit.Auth;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class TokenStructureTests
{
	private static readonly string[] ExpectedClaims =
	[
		JwtRegisteredClaimNames.Sub,
		JwtRegisteredClaimNames.Jti,
		LSCoreAuthClaims.Identifier,
		LSCoreAuthClaims.TokenType,
		"exp",
		"iss",
		"aud",
	];

	private static LSCoreJwt Login(out LSCoreAuthUserPassConfiguration configuration)
	{
		configuration = Fixtures.Configuration();
		return Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password);
	}

	[Fact]
	public void Access_token_carries_exactly_the_expected_claims()
	{
		var jwt = Login(out _);

		JwtTestTokens
			.Read(jwt.AccessToken)
			.Claims.Select(claim => claim.Type)
			.ShouldBe(ExpectedClaims, ignoreOrder: true);
	}

	[Fact]
	public void Refresh_token_carries_exactly_the_expected_claims()
	{
		var jwt = Login(out _);

		JwtTestTokens
			.Read(jwt.RefreshToken)
			.Claims.Select(claim => claim.Type)
			.ShouldBe(ExpectedClaims, ignoreOrder: true);
	}

	/// <summary>
	/// The token-type claim is what stops a refresh token from being replayed as a bearer
	/// credential. If it ever went missing, the two tokens would again be interchangeable and a
	/// stolen refresh token would grant API access for its whole (much longer) lifetime.
	/// </summary>
	[Fact]
	public void Access_and_refresh_tokens_are_distinguishable_by_their_token_type_claim()
	{
		var jwt = Login(out _);

		TokenType(jwt.AccessToken).ShouldBe(LSCoreAuthTokenTypes.Access);
		TokenType(jwt.RefreshToken).ShouldBe(LSCoreAuthTokenTypes.Refresh);
	}

	/// <summary>
	/// The audiences differ as a second, independent guard: even a validator that ignored the
	/// token-type claim would reject a refresh token presented to the API.
	/// </summary>
	[Fact]
	public void Access_and_refresh_tokens_are_issued_for_different_audiences()
	{
		var jwt = Login(out var configuration);

		JwtTestTokens.Read(jwt.AccessToken).Audiences.ShouldBe([configuration.Audience]);
		JwtTestTokens.Read(jwt.RefreshToken).Audiences.ShouldBe([configuration.RefreshAudience]);
		configuration.RefreshAudience.ShouldNotBe(configuration.Audience);
	}

	[Fact]
	public void Both_tokens_carry_the_configured_issuer()
	{
		var jwt = Login(out var configuration);

		JwtTestTokens.Read(jwt.AccessToken).Issuer.ShouldBe(configuration.Issuer);
		JwtTestTokens.Read(jwt.RefreshToken).Issuer.ShouldBe(configuration.Issuer);
	}

	[Fact]
	public void Sub_and_identifier_claims_both_carry_the_entity_identifier()
	{
		var jwt = Login(out _);
		var token = JwtTestTokens.Read(jwt.AccessToken);

		var subject = token.Claims.Single(x => x.Type == JwtRegisteredClaimNames.Sub).Value;
		var identifier = token.Claims.Single(x => x.Type == LSCoreAuthClaims.Identifier).Value;

		subject.ShouldBe(Fixtures.Identifier.ToString());
		identifier.ShouldBe(subject);
	}

	[Fact]
	public void Every_issued_token_gets_its_own_jti()
	{
		var manager = Fixtures.Manager(Fixtures.Repository());

		var first = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);
		var second = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		new[] { first.AccessToken, first.RefreshToken, second.AccessToken, second.RefreshToken }
			.Select(Jti)
			.Distinct()
			.Count()
			.ShouldBe(4);
	}

	[Fact]
	public void Tokens_are_signed_with_hmac_sha256()
	{
		var jwt = Login(out _);
		var token = JwtTestTokens.Read(jwt.AccessToken);

		token.Header.Alg.ShouldBe(SecurityAlgorithms.HmacSha256);
		token.Header.Typ.ShouldBe("JWT");
	}

	private static string? TokenType(string token) =>
		JwtTestTokens
			.Read(token)
			.Claims.SingleOrDefault(x => x.Type == LSCoreAuthClaims.TokenType)
			?.Value;

	private static string Jti(string token) =>
		JwtTestTokens.Read(token).Claims.Single(x => x.Type == JwtRegisteredClaimNames.Jti).Value;
}
