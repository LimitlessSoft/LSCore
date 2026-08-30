using LSCore.Auth.UserPass.Domain;
using LSCore.Exceptions;
using LSCore.TestKit.Logging;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class AuthenticateTests
{
	[Fact]
	public void Authenticate_unknown_identifier_throws_forbidden() =>
		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository()).Authenticate(9999, Fixtures.Password)
		);

	[Fact]
	public void Authenticate_wrong_password_throws_forbidden() =>
		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository()).Authenticate(Fixtures.Identifier, "wrong")
		);

	/// <summary>
	/// Both failure modes must be indistinguishable to the caller. If one of them ever became a
	/// different exception -- or carried a message -- the login endpoint would leak which
	/// identifiers exist.
	/// </summary>
	[Fact]
	public void Authenticate_unknown_identifier_and_wrong_password_fail_identically()
	{
		var manager = Fixtures.Manager(Fixtures.Repository());

		var unknown = Should.Throw<LSCoreForbiddenException>(() =>
			manager.Authenticate(9999, Fixtures.Password)
		);
		var wrongPassword = Should.Throw<LSCoreForbiddenException>(() =>
			manager.Authenticate(Fixtures.Identifier, "wrong")
		);

		wrongPassword.GetType().ShouldBe(unknown.GetType());
		wrongPassword.Message.ShouldBe(unknown.Message);
	}

	[Fact]
	public void Authenticate_valid_credentials_returns_both_tokens()
	{
		var jwt = Fixtures
			.Manager(Fixtures.Repository())
			.Authenticate(Fixtures.Identifier, Fixtures.Password);

		jwt.AccessToken.ShouldNotBeNullOrWhiteSpace();
		jwt.RefreshToken.ShouldNotBeNullOrWhiteSpace();
		jwt.AccessToken.ShouldNotBe(jwt.RefreshToken);
	}

	/// <summary>
	/// A stored value BCrypt cannot parse must reject the login, never escape as a server fault.
	/// BCrypt.Net throws a different exception for each flavour of malformed hash, so a login
	/// against a legacy or corrupted user table would otherwise be a 500 rather than a 403.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("plaintext-password")]
	[InlineData("$2a$")]
	[InlineData("$2a$12$")]
	[InlineData("$2a$12$too-short-to-be-a-hash")]
	public void Authenticate_unusable_stored_hash_is_rejected_instead_of_throwing(string storedHash)
	{
		var manager = Fixtures.Manager(Fixtures.Repository(storedHash));

		Should.Throw<LSCoreForbiddenException>(() =>
			manager.Authenticate(Fixtures.Identifier, Fixtures.Password)
		);
	}

	[Fact]
	public void Authenticate_null_stored_password_is_rejected()
	{
		var manager = Fixtures.Manager(Fixtures.Repository(null!));

		Should.Throw<LSCoreForbiddenException>(() =>
			manager.Authenticate(Fixtures.Identifier, null!)
		);
	}

	[Fact]
	public void Authenticate_empty_password_attempt_is_rejected() =>
		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(Fixtures.Repository()).Authenticate(Fixtures.Identifier, string.Empty)
		);

	[Fact]
	public void Authenticate_queries_the_repository_exactly_once()
	{
		var repository = Fixtures.Repository();

		Fixtures.Manager(repository).Authenticate(Fixtures.Identifier, Fixtures.Password);

		repository.Lookups.ShouldBe([Fixtures.Identifier]);
	}

	[Fact]
	public void Authenticate_persists_the_issued_refresh_token_exactly_once()
	{
		var repository = Fixtures.Repository();

		var jwt = Fixtures.Manager(repository).Authenticate(Fixtures.Identifier, Fixtures.Password);

		repository.RefreshTokenWrites.ShouldBe([(Fixtures.Identifier, jwt.RefreshToken)]);
	}

	/// <summary>
	/// A failed login must not disturb the refresh token already held by the account, or a wrong
	/// password would log the real user out everywhere.
	/// </summary>
	[Fact]
	public void Authenticate_failure_leaves_the_stored_refresh_token_untouched()
	{
		var repository = Fixtures.Repository(refreshToken: "existing-token");

		Should.Throw<LSCoreForbiddenException>(() =>
			Fixtures.Manager(repository).Authenticate(Fixtures.Identifier, "wrong")
		);

		repository.RefreshTokenWrites.ShouldBeEmpty();
	}

	/// <summary>
	/// LSCore hashes with BCrypt's <c>EnhancedHashPassword</c>, which pre-hashes with SHA-384, so
	/// a hash produced by plain <c>BCrypt.HashPassword</c> never verifies. Accepting one silently
	/// would be a downgrade, so it takes an explicit opt-in.
	/// </summary>
	[Fact]
	public void Authenticate_legacy_bcrypt_hash_is_rejected_by_default()
	{
		var legacyHash = BCrypt.Net.BCrypt.HashPassword(Fixtures.Password, Fixtures.FastWorkFactor);
		var manager = Fixtures.Manager(Fixtures.Repository(legacyHash));

		Should.Throw<LSCoreForbiddenException>(() =>
			manager.Authenticate(Fixtures.Identifier, Fixtures.Password)
		);
	}

	[Fact]
	public void Authenticate_legacy_bcrypt_hash_is_accepted_when_migration_is_allowed()
	{
		var legacyHash = BCrypt.Net.BCrypt.HashPassword(Fixtures.Password, Fixtures.FastWorkFactor);
		var manager = Fixtures.Manager(
			Fixtures.Repository(legacyHash),
			Fixtures.Configuration(configuration => configuration.AllowLegacyBCryptHashes = true)
		);

		manager.Authenticate(Fixtures.Identifier, Fixtures.Password).AccessToken.ShouldNotBeEmpty();
	}

	/// <summary>
	/// The wrong password must stay wrong on the migration path -- the opt-in relaxes which hash
	/// format is accepted, never whether the password matched.
	/// </summary>
	[Fact]
	public void Authenticate_wrong_password_is_rejected_even_when_migration_is_allowed()
	{
		var legacyHash = BCrypt.Net.BCrypt.HashPassword(Fixtures.Password, Fixtures.FastWorkFactor);
		var manager = Fixtures.Manager(
			Fixtures.Repository(legacyHash),
			Fixtures.Configuration(configuration => configuration.AllowLegacyBCryptHashes = true)
		);

		Should.Throw<LSCoreForbiddenException>(() =>
			manager.Authenticate(Fixtures.Identifier, "wrong")
		);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Authenticate_legacy_bcrypt_hash_is_always_logged(bool allowLegacyHashes)
	{
		var provider = new CapturingLoggerProvider();
		var legacyHash = BCrypt.Net.BCrypt.HashPassword(Fixtures.Password, Fixtures.FastWorkFactor);
		var manager = Fixtures.Manager(
			Fixtures.Repository(legacyHash),
			Fixtures.Configuration(configuration =>
				configuration.AllowLegacyBCryptHashes = allowLegacyHashes
			),
			Fixtures.Logger(provider)
		);

		try
		{
			manager.Authenticate(Fixtures.Identifier, Fixtures.Password);
		}
		catch (LSCoreForbiddenException)
		{
			// The rejected case is the one the warning matters most for: without it, a migrated
			// user table fails every login with no diagnostic at all.
		}

		var warning = provider.AtLeast(LogLevel.Warning).ShouldHaveSingleItem();
		warning.Message.ShouldContain("plain BCrypt hash");
	}

	[Fact]
	public void Authenticate_logs_nothing_for_an_ordinary_login()
	{
		var provider = new CapturingLoggerProvider();
		var manager = Fixtures.Manager(Fixtures.Repository(), logger: Fixtures.Logger(provider));

		manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		provider.Entries.ShouldBeEmpty();
	}

	/// <summary>The logger is optional, so the manager must be usable without one.</summary>
	[Fact]
	public void Authenticate_works_without_a_logger()
	{
		var legacyHash = BCrypt.Net.BCrypt.HashPassword(Fixtures.Password, Fixtures.FastWorkFactor);
		var manager = new LSCoreAuthUserPassManager<long>(
			Fixtures.Repository(legacyHash),
			Fixtures.Configuration()
		);

		Should.Throw<LSCoreForbiddenException>(() =>
			manager.Authenticate(Fixtures.Identifier, Fixtures.Password)
		);
	}

	[Fact]
	public void Authenticate_issues_a_fresh_pair_on_every_login()
	{
		var repository = Fixtures.Repository();
		var manager = Fixtures.Manager(repository);

		var first = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);
		var second = manager.Authenticate(Fixtures.Identifier, Fixtures.Password);

		second.AccessToken.ShouldNotBe(first.AccessToken);
		second.RefreshToken.ShouldNotBe(first.RefreshToken);
		repository.RefreshTokenWrites.Count.ShouldBe(2);
	}
}
