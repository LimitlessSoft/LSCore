using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;
using LSCore.Auth.Contracts;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace LSCore.Auth.UserPass.Domain;

public class LSCoreAuthUserPassManager<TEntityIdentifier>(
	ILSCoreAuthUserPassIdentityEntityRepository<TEntityIdentifier> userPassIdentityEntityRepository,
	LSCoreAuthUserPassConfiguration configuration,
	ILogger<LSCoreAuthUserPassManager<TEntityIdentifier>>? logger = null
) : ILSCoreAuthUserPassManager<TEntityIdentifier>
{
	public LSCoreJwt Authenticate(TEntityIdentifier identifier, string password)
	{
		var entity = userPassIdentityEntityRepository.GetOrDefault(identifier);
		if (entity == null)
			throw new LSCoreForbiddenException();

		if (!VerifyPassword(identifier, password, entity.Password))
			throw new LSCoreForbiddenException();

		var accessToken = GenerateJwt(
			entity.Identifier,
			TimeSpan.FromMinutes(configuration.AccessTokenExpirationMinutes)
		);
		var refreshToken = GenerateJwt(
			entity.Identifier,
			TimeSpan.FromDays(configuration.RefreshTokenExpirationDays)
		);

		userPassIdentityEntityRepository.SetRefreshToken(entity.Identifier, refreshToken);

		return new LSCoreJwt { AccessToken = accessToken, RefreshToken = refreshToken };
	}

	/// <summary>
	/// Verifies <paramref name="password"/> against the stored <paramref name="storedHash"/>.
	/// </summary>
	/// <remarks>
	/// Stored hashes are expected to come from
	/// <see cref="LSCoreAuthUserPassHelpers.HashPassword"/>, which uses BCrypt's
	/// <c>EnhancedHashPassword</c>. Hashes produced by plain
	/// <c>BCrypt.HashPassword</c> are well-formed and indistinguishable by sight, but never verify
	/// with <c>EnhancedVerify</c>, so without the retry below a migrated user table would fail
	/// every login with no diagnostic.
	///
	/// A stored value that is not a usable BCrypt hash at all -- missing, blank or truncated --
	/// rejects the login instead of throwing out of <c>Authenticate</c>.
	/// </remarks>
	/// <param name="identifier">The unique identifier of the user, logged on a mismatch.</param>
	/// <param name="password">The raw password to verify.</param>
	/// <param name="storedHash">The hash the password is verified against.</param>
	/// <returns><c>true</c> if the password is accepted.</returns>
	private bool VerifyPassword(TEntityIdentifier identifier, string password, string storedHash)
	{
		if (string.IsNullOrWhiteSpace(storedHash))
			return false;

		try
		{
			if (BCrypt.Net.BCrypt.EnhancedVerify(password, storedHash))
				return true;

			if (!BCrypt.Net.BCrypt.Verify(password, storedHash))
				return false;
		}
		catch (Exception exception)
			when (exception is SaltParseException or ArgumentException or IndexOutOfRangeException)
		{
			// Expected if the password is not saved as a BCrypt hash. Which of these BCrypt.Net
			// throws depends on how the stored value is malformed -- "$2a$" raises
			// IndexOutOfRangeException, "$2a$12$" ArgumentOutOfRangeException, anything
			// unparseable a SaltParseException -- and none of them means a server fault, so they
			// all map to a rejected login rather than escaping Authenticate.
			return false;
		}

		if (configuration.AllowLegacyBCryptHashes)
		{
			logger?.LogWarning(
				"Password for {Identifier} is stored as a plain BCrypt hash and was accepted "
					+ "because AllowLegacyBCryptHashes is enabled. Rehash it with "
					+ "LSCoreAuthUserPassHelpers.HashPassword, and turn the option back off once "
					+ "every user has been migrated.",
				identifier
			);
			return true;
		}

		logger?.LogWarning(
			"Password for {Identifier} is stored as a plain BCrypt hash, but LSCore verifies "
				+ "with BCrypt EnhancedVerify, so the login was rejected even though the password "
				+ "matched. Rehash the password with LSCoreAuthUserPassHelpers.HashPassword, or "
				+ "set AllowLegacyBCryptHashes on LSCoreAuthUserPassConfiguration to accept the "
				+ "old hashes while migrating.",
			identifier
		);
		return false;
	}

	/// <summary>
	/// Generates a JWT token using the provided <paramref name="identifier"/> and
	/// <paramref name="expirationInterval"/>.
	/// </summary>
	/// <param name="identifier">The unique identifier of the user.</param>
	/// <param name="expirationInterval">The interval after which the token will expire.</param>
	/// <returns>Returns a string representing the generated JWT token.</returns>
	private string GenerateJwt(TEntityIdentifier identifier, TimeSpan expirationInterval)
	{
		var securityKey = new SymmetricSecurityKey(
			Encoding.UTF8.GetBytes(configuration.SecurityKey)
		);
		var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, identifier!.ToString()!),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim(LSCoreAuthClaims.Identifier, identifier!.ToString()!)
		};

		var token = new JwtSecurityToken(
			configuration.Issuer,
			configuration.Audience,
			claims,
			expires: DateTime.Now.Add(expirationInterval),
			signingCredentials: credentials
		);

		return new JwtSecurityTokenHandler().WriteToken(token);
	}
}
