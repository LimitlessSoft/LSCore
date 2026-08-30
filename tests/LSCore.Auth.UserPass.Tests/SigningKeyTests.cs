using System.Text;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Auth.UserPass.Domain;
using LSCore.TestKit.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.IdentityModel.Tokens;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

public class SigningKeyTests
{
	/// <summary>
	/// A key shorter than 128 bits cannot sign HS256 and used to surface as an opaque
	/// <c>IDX10653</c> on the first user login, i.e. as a 500 in production. It is now rejected at
	/// startup, naming the setting.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("short")]
	[InlineData("123456789012345")]
	public void AddLSCoreAuthUserPass_rejects_a_security_key_too_short_for_hs256(string securityKey)
	{
		var exception = Should.Throw<ArgumentException>(() =>
			Register(Fixtures.Configuration(x => x.SecurityKey = securityKey))
		);

		exception.Message.ShouldContain(nameof(LSCoreAuthUserPassConfiguration.SecurityKey));
	}

	/// <summary>
	/// Documents a wart. <c>MinSecurityKeyBytes</c> is 16, but Microsoft.IdentityModel refuses to
	/// sign HS256 with fewer than 256 bits, so a 16-byte key clears the startup check and then
	/// throws <c>IDX10720</c> on the first login -- the very failure mode the startup check was
	/// added to prevent. The guard belongs at 32 bytes.
	/// </summary>
	[Fact]
	public void A_sixteen_byte_key_passes_startup_validation_but_cannot_sign()
	{
		var securityKey = new string('k', LSCoreAuthUserPassConfiguration.MinSecurityKeyBytes);
		Encoding.UTF8.GetByteCount(securityKey).ShouldBe(16);
		var configuration = Fixtures.Configuration(x => x.SecurityKey = securityKey);

		Should.NotThrow(() => Register(configuration));

		var exception = Should.Throw<ArgumentOutOfRangeException>(() =>
			Fixtures
				.Manager(Fixtures.Repository(), configuration)
				.Authenticate(Fixtures.Identifier, Fixtures.Password)
		);
		exception.Message.ShouldContain("IDX10720");
	}

	[Fact]
	public void A_key_of_at_least_thirty_two_bytes_signs_and_validates()
	{
		var configuration = Fixtures.Configuration(x => x.SecurityKey = new string('k', 32));

		Should.NotThrow(() => Register(configuration));
		Should.NotThrow(() =>
			Fixtures.ValidateAsAccessToken(
				Fixtures
					.Manager(Fixtures.Repository(), configuration)
					.Authenticate(Fixtures.Identifier, Fixtures.Password)
					.AccessToken,
				configuration
			)
		);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddLSCoreAuthUserPass_rejects_an_empty_issuer(string issuer)
	{
		var exception = Should.Throw<ArgumentException>(() =>
			Register(Fixtures.Configuration(x => x.Issuer = issuer))
		);

		exception.Message.ShouldContain(nameof(LSCoreAuthUserPassConfiguration.Issuer));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddLSCoreAuthUserPass_rejects_an_empty_audience(string audience)
	{
		var exception = Should.Throw<ArgumentException>(() =>
			Register(Fixtures.Configuration(x => x.Audience = audience))
		);

		exception.Message.ShouldContain(nameof(LSCoreAuthUserPassConfiguration.Audience));
	}

	[Fact]
	public void AddLSCoreAuthUserPass_rejects_a_null_configuration() =>
		Should.Throw<ArgumentNullException>(() => Register(null!));

	/// <summary>
	/// The signature is the only thing standing between a forged claim set and an authenticated
	/// request, so each of these must be rejected rather than merely unparsed.
	/// </summary>
	[Fact]
	public void A_token_signed_with_a_different_key_is_rejected()
	{
		var token = JwtTestTokens.Create(Fixtures.Claims(), securityKey: Fixtures.OtherSecurityKey);

		Should.Throw<SecurityTokenSignatureKeyNotFoundException>(() =>
			Fixtures.ValidateAsAccessToken(token, Fixtures.Configuration())
		);
	}

	[Fact]
	public void A_tampered_payload_is_rejected()
	{
		var configuration = Fixtures.Configuration();
		var token = Fixtures
			.Manager(Fixtures.Repository(), configuration)
			.Authenticate(Fixtures.Identifier, Fixtures.Password)
			.AccessToken;

		Should.Throw<SecurityTokenException>(() =>
			Fixtures.ValidateAsAccessToken(JwtTestTokens.Tamper(token), configuration)
		);
	}

	/// <summary>
	/// Algorithm confusion: an unsigned token must never be accepted just because its claims look
	/// right. Accepting one would let anybody mint an administrator token by hand.
	/// </summary>
	[Fact]
	public void An_unsigned_token_is_rejected()
	{
		var token = JwtTestTokens.CreateUnsigned(Fixtures.Claims());

		Should.Throw<SecurityTokenException>(() =>
			Fixtures.ValidateAsAccessToken(token, Fixtures.Configuration())
		);
	}

	/// <summary>
	/// The other half of algorithm confusion: a token signed with an asymmetric algorithm the
	/// attacker holds the private key for must not satisfy a symmetric HS256 configuration.
	/// </summary>
	[Fact]
	public void A_token_signed_with_rs256_is_rejected_when_hs256_is_expected()
	{
		var token = Fixtures.Rs256Token();

		Should.Throw<SecurityTokenException>(() =>
			Fixtures.ValidateAsAccessToken(token, Fixtures.Configuration())
		);
	}

	private static void Register(LSCoreAuthUserPassConfiguration configuration) =>
		WebApplication
			.CreateBuilder()
			.AddLSCoreAuthUserPass<
				long,
				LSCoreAuthUserPassManager<long>,
				FakeUserPassRepository<long>
			>(configuration);
}
