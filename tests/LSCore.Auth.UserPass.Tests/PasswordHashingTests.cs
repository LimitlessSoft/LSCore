using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.Domain;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class PasswordHashingTests
{
	[Fact]
	public void HashPassword_produces_a_hash_that_enhanced_verify_accepts() =>
		BCrypt.Net.BCrypt.EnhancedVerify(Fixtures.Password, Fixtures.Hash()).ShouldBeTrue();

	[Fact]
	public void HashPassword_uses_a_random_salt_so_two_hashes_of_one_password_differ()
	{
		var first = Fixtures.Hash();
		var second = Fixtures.Hash();

		second.ShouldNotBe(first);
		BCrypt.Net.BCrypt.EnhancedVerify(Fixtures.Password, first).ShouldBeTrue();
		BCrypt.Net.BCrypt.EnhancedVerify(Fixtures.Password, second).ShouldBeTrue();
	}

	[Fact]
	public void HashPassword_rejects_a_wrong_password() =>
		BCrypt.Net.BCrypt.EnhancedVerify("not the password", Fixtures.Hash()).ShouldBeFalse();

	/// <summary>
	/// The work factor is embedded in the hash, which is what lets it be raised later without
	/// invalidating the passwords already stored. Only a few of the 4..31 range are exercised --
	/// each increment doubles the cost, so the higher ones prove nothing but slowness.
	/// </summary>
	[Theory]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	public void HashPassword_records_the_work_factor_it_was_given(int workFactor)
	{
		var hash = LSCoreAuthUserPassHelpers.HashPassword(Fixtures.Password, workFactor);

		hash.ShouldStartWith($"$2a${workFactor:D2}$");
		BCrypt.Net.BCrypt.EnhancedVerify(Fixtures.Password, hash).ShouldBeTrue();
	}

	[Theory]
	[InlineData(LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor - 1)]
	[InlineData(LSCoreAuthUserPassConfiguration.MaxPasswordHashWorkFactor + 1)]
	[InlineData(0)]
	[InlineData(-1)]
	public void HashPassword_rejects_a_work_factor_outside_the_supported_range(int workFactor) =>
		Should.Throw<ArgumentOutOfRangeException>(() =>
			LSCoreAuthUserPassHelpers.HashPassword(Fixtures.Password, workFactor)
		);

	[Fact]
	public void HashPassword_takes_the_work_factor_from_the_configuration()
	{
		var configuration = Fixtures.Configuration(x => x.PasswordHashWorkFactor = 5);

		LSCoreAuthUserPassHelpers
			.HashPassword(Fixtures.Password, configuration)
			.ShouldStartWith("$2a$05$");
	}

	/// <summary>
	/// The work factor is a deliberate, fixed cost -- not something the caller can accidentally
	/// drift. 12 is the recommended floor for BCrypt on current hardware.
	/// </summary>
	[Fact]
	public void The_default_work_factor_is_twelve()
	{
		LSCoreAuthUserPassConfiguration.DefaultPasswordHashWorkFactor.ShouldBe(12);
		new LSCoreAuthUserPassConfiguration
		{
			SecurityKey = "an-obviously-fake-local-key-0123456789",
			Issuer = "issuer",
			Audience = "audience",
		}.PasswordHashWorkFactor.ShouldBe(12);
	}

	/// <summary>
	/// The two BCrypt families are visually identical -- both are <c>$2a$NN$...</c> -- but
	/// <c>Enhanced*</c> pre-hashes with SHA-384, so a hash from one never verifies with the other.
	/// A user table migrated from plain BCrypt therefore fails every login unless
	/// <c>AllowLegacyBCryptHashes</c> is turned on, which is exactly why that option exists.
	/// </summary>
	[Fact]
	public void Plain_bcrypt_hashes_do_not_verify_with_enhanced_verify()
	{
		var legacyHash = BCrypt.Net.BCrypt.HashPassword(Fixtures.Password, Fixtures.FastWorkFactor);

		legacyHash.ShouldStartWith("$2a$");
		BCrypt.Net.BCrypt.Verify(Fixtures.Password, legacyHash).ShouldBeTrue();
		BCrypt.Net.BCrypt.EnhancedVerify(Fixtures.Password, legacyHash).ShouldBeFalse();
	}

	[Fact]
	public void Enhanced_hashes_do_not_verify_with_plain_verify() =>
		BCrypt.Net.BCrypt.Verify(Fixtures.Password, Fixtures.Hash()).ShouldBeFalse();

	[Theory]
	[InlineData("пароль")]
	[InlineData("パスワード")]
	[InlineData("🔐🔐🔐")]
	[InlineData("Ćirilica i ćevapi — šđžčć")]
	public void Unicode_passwords_round_trip(string password) =>
		BCrypt.Net.BCrypt.EnhancedVerify(password, Fixtures.Hash(password)).ShouldBeTrue();

	/// <summary>
	/// Plain BCrypt silently truncates at 72 bytes, so two long passwords sharing a prefix would
	/// collide. The SHA-384 pre-hash removes the limit; without it, anything after the 72nd byte
	/// of a passphrase would be ignored.
	/// </summary>
	[Fact]
	public void Long_passwords_differing_only_after_the_bcrypt_truncation_point_do_not_collide()
	{
		var prefix = new string('a', 72);
		var first = prefix + "first";
		var second = prefix + "second";

		var hash = Fixtures.Hash(first);

		BCrypt.Net.BCrypt.EnhancedVerify(first, hash).ShouldBeTrue();
		BCrypt.Net.BCrypt.EnhancedVerify(second, hash).ShouldBeFalse();
	}

	[Fact]
	public void An_empty_password_round_trips() =>
		BCrypt.Net.BCrypt.EnhancedVerify(string.Empty, Fixtures.Hash(string.Empty)).ShouldBeTrue();

	[Fact]
	public void HashPassword_rejects_a_null_password() =>
		Should.Throw<ArgumentNullException>(() =>
			LSCoreAuthUserPassHelpers.HashPassword(null!, Fixtures.FastWorkFactor)
		);

	[Fact]
	public void The_supported_work_factor_range_is_the_one_bcrypt_accepts()
	{
		LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor.ShouldBe(4);
		LSCoreAuthUserPassConfiguration.MaxPasswordHashWorkFactor.ShouldBe(31);
	}
}
