using CsCheck;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.Domain;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// The password round trip.
///
/// <para>
/// Every property here pins the work factor to <see cref="FastWorkFactor"/>. The production
/// default is 12, which is roughly a quarter of a second per hash by design; at 12 a hundred
/// samples would cost more than the entire rest of the solution's test suite. The work factor is
/// stored inside the hash, so lowering it changes the cost of the round trip and nothing about
/// its semantics.
/// </para>
/// </summary>
public class PasswordHashingProperties
{
	private const int FastWorkFactor = LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor;

	/// <summary>
	/// Includes the empty string, which BCrypt accepts as a password, and non-ASCII, which is
	/// where a byte-versus-char length assumption shows up.
	/// </summary>
	private static readonly Gen<string> AnyPassword = Gen.String[
		Gen.Char["abzAZ09 !@#$%^&*()_+-=[]{};':\",./<>?\\|`~éüßЖ日"],
		0,
		24
	];

	[Fact]
	public void A_password_always_verifies_against_its_own_hash()
	{
		AnyPassword.Sample(
			password =>
				BCrypt
					.Net.BCrypt.EnhancedVerify(
						password,
						LSCoreAuthUserPassHelpers.HashPassword(password, FastWorkFactor)
					)
					.ShouldBeTrue(),
			iter: Iterations.Bcrypt
		);
	}

	/// <summary>
	/// No password other than the original one verifies. The generator pair is filtered to
	/// distinct values, which is the whole precondition -- there is no length or prefix caveat,
	/// because <c>EnhancedHashPassword</c> pre-hashes with SHA-384 and so does not inherit
	/// BCrypt's 72-byte truncation.
	/// </summary>
	[Fact]
	public void No_other_password_verifies_against_a_hash()
	{
		Gen.Select(AnyPassword, AnyPassword)
			.Where((password, other) => password != other)
			.Sample(
				(password, other) =>
					BCrypt
						.Net.BCrypt.EnhancedVerify(
							other,
							LSCoreAuthUserPassHelpers.HashPassword(password, FastWorkFactor)
						)
						.ShouldBeFalse(),
				iter: Iterations.Bcrypt
			);
	}

	/// <summary>
	/// Hashing is salted, so it is never a function of the password alone: two hashes of one
	/// password differ, and both still verify. A stored hash therefore cannot be used to tell two
	/// accounts with the same password apart.
	/// </summary>
	[Fact]
	public void Hashing_the_same_password_twice_gives_two_different_hashes_that_both_verify()
	{
		AnyPassword.Sample(
			password =>
			{
				var first = LSCoreAuthUserPassHelpers.HashPassword(password, FastWorkFactor);
				var second = LSCoreAuthUserPassHelpers.HashPassword(password, FastWorkFactor);

				first.ShouldNotBe(second);
				BCrypt.Net.BCrypt.EnhancedVerify(password, first).ShouldBeTrue();
				BCrypt.Net.BCrypt.EnhancedVerify(password, second).ShouldBeTrue();
			},
			iter: Iterations.Bcrypt
		);
	}

	/// <summary>
	/// Any work factor BCrypt accepts is accepted here, and the resulting hash still round-trips.
	/// The upper end of the range is excluded on cost grounds only: each increment doubles the
	/// work, so a single hash at 31 would take hours.
	/// </summary>
	[Fact]
	public void The_round_trip_holds_at_every_work_factor_cheap_enough_to_test()
	{
		Gen.Select(AnyPassword, Gen.Int[FastWorkFactor, 8])
			.Sample(
				(password, workFactor) =>
				{
					var hash = LSCoreAuthUserPassHelpers.HashPassword(password, workFactor);

					hash.ShouldStartWith($"$2a${workFactor:00}$");
					BCrypt.Net.BCrypt.EnhancedVerify(password, hash).ShouldBeTrue();
				},
				iter: Iterations.Bcrypt
			);
	}

	/// <summary>
	/// A work factor outside BCrypt's range is rejected by LSCore before BCrypt sees it, so the
	/// caller gets a named argument rather than a provider-specific message.
	/// </summary>
	[Fact]
	public void Any_work_factor_outside_the_supported_range_is_rejected()
	{
		Gen.OneOf(
				Gen.Int[
					int.MinValue,
					LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor - 1
				],
				Gen.Int[LSCoreAuthUserPassConfiguration.MaxPasswordHashWorkFactor + 1, int.MaxValue]
			)
			.Sample(
				workFactor =>
					Should
						.Throw<ArgumentOutOfRangeException>(() =>
							LSCoreAuthUserPassHelpers.HashPassword("password", workFactor)
						)
						.ParamName.ShouldBe("workFactor"),
				iter: Iterations.Pure
			);
	}
}
