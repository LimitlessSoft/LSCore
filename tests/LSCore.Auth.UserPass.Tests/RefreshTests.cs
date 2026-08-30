using LSCore.Auth.Contracts.Constants;
using LSCore.Exceptions;
using LSCore.TestKit.Auth;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class RefreshTests
{
	[Fact]
	public void Refresh_exchanges_a_valid_refresh_token_for_a_new_pair()
	{
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository);
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		var refreshed = manager.Refresh(issued.RefreshToken);

		refreshed.AccessToken.ShouldNotBeNullOrWhiteSpace();
		refreshed.RefreshToken.ShouldNotBeNullOrWhiteSpace();
		refreshed.RefreshToken.ShouldNotBe(issued.RefreshToken);
	}

	/// <summary>
	/// Rotation is what limits the damage of a stolen refresh token: once it has been exchanged
	/// it is no longer the persisted one, so a second use is refused.
	/// </summary>
	[Fact]
	public void Refresh_rotates_the_token_so_the_old_one_stops_working()
	{
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository);
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		manager.Refresh(issued.RefreshToken);

		Should.Throw<LSCoreForbiddenException>(() => manager.Refresh(issued.RefreshToken));
	}

	[Fact]
	public void Refresh_persists_the_rotated_token()
	{
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository);
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		var refreshed = manager.Refresh(issued.RefreshToken);

		repository.RefreshTokenWrites[^1].ShouldBe((Fixtures.Identifier, refreshed.RefreshToken));
	}

	/// <summary>
	/// An access token has the wrong audience and the wrong token type, so it cannot be traded up
	/// for a fresh, long-lived pair.
	/// </summary>
	[Fact]
	public void Refresh_rejects_an_access_token()
	{
		var manager = Fixtures.Manager(Fixtures.Repository());
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		Should.Throw<LSCoreForbiddenException>(() => manager.Refresh(issued.AccessToken));
	}

	/// <summary>
	/// The audience alone is not relied upon: a token minted for the refresh audience but marked
	/// as an access token is still refused, so the two checks are genuinely independent.
	/// </summary>
	[Fact]
	public void Refresh_rejects_a_refresh_audience_token_whose_type_claim_says_access()
	{
		var configuration = Fixtures.Configuration();
		var token = JwtTestTokens.Create(
			Fixtures.Claims(LSCoreAuthTokenTypes.Access),
			audience: configuration.RefreshAudience
		);

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository(), configuration).Refresh(token)
		);
	}

	[Fact]
	public void Refresh_rejects_a_token_missing_the_token_type_claim()
	{
		var configuration = Fixtures.Configuration();
		var claims = Fixtures
			.Claims()
			.Where(claim => claim.Type != LSCoreAuthClaims.TokenType)
			.ToArray();
		var token = JwtTestTokens.Create(claims, audience: configuration.RefreshAudience);

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository(), configuration).Refresh(token)
		);
	}

	[Fact]
	public void Refresh_rejects_a_token_missing_the_identifier_claim()
	{
		var configuration = Fixtures.Configuration();
		var claims = Fixtures
			.Claims(LSCoreAuthTokenTypes.Refresh)
			.Where(claim => claim.Type != LSCoreAuthClaims.Identifier)
			.ToArray();
		var token = JwtTestTokens.Create(claims, audience: configuration.RefreshAudience);

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository(), configuration).Refresh(token)
		);
	}

	/// <summary>
	/// A signed token whose identifier does not convert to the entity's identifier type is a
	/// misconfiguration, not a server fault -- it must be a 403, never an unhandled
	/// <c>ArgumentException</c> out of <c>TypeConverter</c>.
	/// </summary>
	[Fact]
	public void Refresh_rejects_an_identifier_that_does_not_convert()
	{
		var configuration = Fixtures.Configuration();
		var token = JwtTestTokens.Create(
			Fixtures.Claims(LSCoreAuthTokenTypes.Refresh, "not-a-long"),
			audience: configuration.RefreshAudience
		);

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository(), configuration).Refresh(token)
		);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("not-a-jwt")]
	[InlineData("a.b.c")]
	public void Refresh_rejects_a_malformed_token(string refreshToken) =>
		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository()).Refresh(refreshToken)
		);

	[Fact]
	public void Refresh_rejects_a_token_signed_with_a_different_key()
	{
		var configuration = Fixtures.Configuration();
		var token = JwtTestTokens.Create(
			Fixtures.Claims(LSCoreAuthTokenTypes.Refresh),
			audience: configuration.RefreshAudience,
			securityKey: Fixtures.OtherSecurityKey
		);

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository(), configuration).Refresh(token)
		);
	}

	[Fact]
	public void Refresh_rejects_an_expired_refresh_token()
	{
		var configuration = Fixtures.Configuration(x => x.TokenSkew = TimeSpan.Zero);
		var token = JwtTestTokens.Create(
			Fixtures.Claims(LSCoreAuthTokenTypes.Refresh),
			audience: configuration.RefreshAudience,
			expires: DateTime.UtcNow.AddMinutes(-1)
		);

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository(), configuration).Refresh(token)
		);
	}

	[Fact]
	public void Refresh_rejects_a_token_for_an_entity_that_no_longer_exists()
	{
		var configuration = Fixtures.Configuration();
		var manager = Fixtures.Manager(Fixtures.Repository(), configuration);
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		// Same signed token, but presented against a repository that has never heard of the entity.
		var otherManager = Fixtures.Manager(new FakeUserPassRepository<long>(), configuration);

		Should.Throw<LSCoreForbiddenException>(() => otherManager.Refresh(issued.RefreshToken));
	}

	/// <summary>
	/// A perfectly valid, unexpired token that is simply not the one on file must be refused --
	/// this is what makes revocation and rotation mean anything.
	/// </summary>
	[Fact]
	public void Refresh_rejects_a_valid_token_that_is_not_the_persisted_one()
	{
		var configuration = Fixtures.Configuration();
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository, configuration);
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		var forgedButValid = JwtTestTokens.Create(
			Fixtures.Claims(LSCoreAuthTokenTypes.Refresh),
			audience: configuration.RefreshAudience
		);
		forgedButValid.ShouldNotBe(issued.RefreshToken);

		Should.Throw<LSCoreForbiddenException>(() => manager.Refresh(forgedButValid));
	}

	[Fact]
	public void Refresh_rejects_every_token_when_none_is_persisted()
	{
		var configuration = Fixtures.Configuration();
		var token = JwtTestTokens.Create(
			Fixtures.Claims(LSCoreAuthTokenTypes.Refresh),
			audience: configuration.RefreshAudience
		);

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository(), configuration).Refresh(token)
		);
	}

	[Fact]
	public void RevokeRefreshToken_clears_the_persisted_token()
	{
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository);
		manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		manager.RevokeRefreshToken(Fixtures.Identifier);

		repository.RefreshTokenWrites[^1].ShouldBe((Fixtures.Identifier, (string?)null));
	}

	[Fact]
	public void Refresh_after_a_revocation_is_rejected()
	{
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository);
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		manager.RevokeRefreshToken(Fixtures.Identifier);

		Should.Throw<LSCoreForbiddenException>(() => manager.Refresh(issued.RefreshToken));
	}

	[Fact]
	public void Refresh_queries_the_repository_exactly_once()
	{
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository);
		var issued = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);
		repository.Lookups.Clear();

		manager.Refresh(issued.RefreshToken);

		repository.Lookups.ShouldBe([Fixtures.Identifier]);
	}
}
