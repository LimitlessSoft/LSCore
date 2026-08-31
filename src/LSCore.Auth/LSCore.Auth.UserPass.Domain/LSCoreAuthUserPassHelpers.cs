using LSCore.Auth.UserPass.Contracts;

namespace LSCore.Auth.UserPass.Domain;

public static class LSCoreAuthUserPassHelpers
{
	private const int MinWorkFactor = LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor;
	private const int MaxWorkFactor = LSCoreAuthUserPassConfiguration.MaxPasswordHashWorkFactor;

	/// <summary>
	/// Hash a raw password using a random salt.
	/// </summary>
	/// <remarks>
	/// The hash is produced by BCrypt's <c>EnhancedHashPassword</c>, which pre-hashes the password
	/// with SHA-384. Such hashes verify only with <c>EnhancedVerify</c>, which is what
	/// <c>LSCoreAuthUserPassManager.Authenticate</c> uses. Hashes produced by plain
	/// <c>BCrypt.HashPassword</c> look identical (<c>$2a$NN$...</c>) but will not verify -- see
	/// <see cref="LSCoreAuthUserPassConfiguration.AllowLegacyBCryptHashes"/> for migrating those.
	/// </remarks>
	/// <param name="rawPassword">The raw password to be hashed.</param>
	/// <param name="workFactor">
	/// BCrypt work factor, between
	/// <see cref="LSCoreAuthUserPassConfiguration.MinPasswordHashWorkFactor"/> and
	/// <see cref="LSCoreAuthUserPassConfiguration.MaxPasswordHashWorkFactor"/>. Defaults to
	/// <see cref="LSCoreAuthUserPassConfiguration.DefaultPasswordHashWorkFactor"/>.
	/// </param>
	/// <returns>The hashed password.</returns>
	public static string HashPassword(
		string rawPassword,
		int workFactor = LSCoreAuthUserPassConfiguration.DefaultPasswordHashWorkFactor
	)
	{
		if (workFactor < MinWorkFactor || workFactor > MaxWorkFactor)
			throw new ArgumentOutOfRangeException(
				nameof(workFactor),
				workFactor,
				$"Work factor must be between {MinWorkFactor} and {MaxWorkFactor}."
			);

		return BCrypt.Net.BCrypt.EnhancedHashPassword(rawPassword, workFactor);
	}

	/// <summary>
	/// Hash a raw password using a random salt and the work factor from
	/// <paramref name="configuration"/>.
	/// </summary>
	/// <param name="rawPassword">The raw password to be hashed.</param>
	/// <param name="configuration">The configuration holding the work factor to use.</param>
	/// <returns>The hashed password.</returns>
	public static string HashPassword(
		string rawPassword,
		LSCoreAuthUserPassConfiguration configuration
	) => HashPassword(rawPassword, configuration.PasswordHashWorkFactor);
}
