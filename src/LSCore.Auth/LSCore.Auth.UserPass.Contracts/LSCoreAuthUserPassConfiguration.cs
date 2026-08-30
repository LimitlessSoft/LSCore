using LSCore.Auth.Contracts;

namespace LSCore.Auth.UserPass.Contracts;

public class LSCoreAuthUserPassConfiguration : LSCoreAuthConfiguration
{
	/// <summary>
	/// Work factor used by <c>LSCoreAuthUserPassHelpers.HashPassword</c> when no explicit one is
	/// given. Every increment doubles the time it takes to hash and to verify a password.
	/// </summary>
	public const int DefaultPasswordHashWorkFactor = 12;

	/// <summary>
	/// Lowest work factor BCrypt accepts.
	/// </summary>
	public const int MinPasswordHashWorkFactor = 4;

	/// <summary>
	/// Highest work factor BCrypt accepts.
	/// </summary>
	public const int MaxPasswordHashWorkFactor = 31;

	/// <summary>
	/// Shortest <see cref="SecurityKey"/> HS256 accepts. Signing with a shorter key throws
	/// <c>IDX10653</c>, so <c>AddLSCoreAuthUserPass</c> rejects one at startup instead.
	/// </summary>
	public const int MinSecurityKeyBytes = 16;

	/// <summary>
	/// Key the tokens are signed with. Must be at least <see cref="MinSecurityKeyBytes"/> bytes
	/// long, which <c>AddLSCoreAuthUserPass</c> verifies at startup.
	/// </summary>
	public required string SecurityKey { get; set; }
	public required string Issuer { get; set; }
	public required string Audience { get; set; }
	public int AccessTokenExpirationMinutes { get; set; } = 30;
	public int RefreshTokenExpirationDays { get; set; } = 7;
	public TimeSpan TokenSkew { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>
	/// Audience of refresh tokens. Deliberately different from <see cref="Audience"/> so that a
	/// refresh token is rejected by the bearer validation of the API it was issued for.
	/// </summary>
	public string RefreshAudience => $"{Audience}:refresh";

	/// <summary>
	/// BCrypt work factor used when hashing passwords. Defaults to
	/// <see cref="DefaultPasswordHashWorkFactor"/>; raise it on faster hardware. Lowering it below
	/// the default is not recommended. Existing hashes keep verifying after a change, because
	/// BCrypt stores the work factor inside the hash.
	/// </summary>
	public int PasswordHashWorkFactor { get; set; } = DefaultPasswordHashWorkFactor;

	/// <summary>
	/// When <c>true</c>, passwords stored as plain <c>BCrypt.HashPassword</c> hashes (as opposed to
	/// the <c>EnhancedHashPassword</c> hashes this library produces) are accepted on login, so an
	/// existing user table can be migrated without locking everyone out. Every such login is
	/// logged as a warning. Defaults to <c>false</c>, in which case those logins are rejected and
	/// the mismatch is still logged.
	/// </summary>
	public bool AllowLegacyBCryptHashes { get; set; }
}
