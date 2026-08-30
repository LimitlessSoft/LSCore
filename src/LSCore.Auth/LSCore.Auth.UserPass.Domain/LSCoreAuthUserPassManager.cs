using System.ComponentModel;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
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

		return IssueTokens(entity.Identifier);
	}

	public LSCoreJwt Refresh(string refreshToken)
	{
		var identifier = ReadRefreshTokenIdentifier(refreshToken);

		var entity = userPassIdentityEntityRepository.GetOrDefault(identifier);
		if (entity == null)
			throw new LSCoreForbiddenException();

		// The token must be the one currently persisted for the entity. This makes rotation
		// effective (an already exchanged token no longer matches) and revocation possible.
		if (!IsCurrentRefreshToken(entity.RefreshToken, refreshToken))
			throw new LSCoreForbiddenException();

		return IssueTokens(entity.Identifier);
	}

	public void RevokeRefreshToken(TEntityIdentifier identifier) =>
		userPassIdentityEntityRepository.SetRefreshToken(identifier, null);

	/// <summary>
	/// Issues a new token pair for the entity and persists the refresh token, replacing the
	/// previous one.
	/// </summary>
	private LSCoreJwt IssueTokens(TEntityIdentifier identifier)
	{
		var accessToken = GenerateJwt(
			identifier,
			LSCoreAuthTokenTypes.Access,
			configuration.Audience,
			TimeSpan.FromMinutes(configuration.AccessTokenExpirationMinutes)
		);
		var refreshToken = GenerateJwt(
			identifier,
			LSCoreAuthTokenTypes.Refresh,
			configuration.RefreshAudience,
			TimeSpan.FromDays(configuration.RefreshTokenExpirationDays)
		);

		userPassIdentityEntityRepository.SetRefreshToken(identifier, refreshToken);

		return new LSCoreJwt { AccessToken = accessToken, RefreshToken = refreshToken };
	}

	/// <summary>
	/// Validates <paramref name="refreshToken"/> as a refresh token and returns the identifier
	/// it was issued for.
	/// </summary>
	/// <exception cref="LSCoreForbiddenException">
	/// Thrown if the token is not a valid refresh token of this application.
	/// </exception>
	private TEntityIdentifier ReadRefreshTokenIdentifier(string refreshToken)
	{
		ClaimsPrincipal principal;
		try
		{
			principal = new JwtSecurityTokenHandler().ValidateToken(
				refreshToken,
				LSCoreAuthUserPassTokenValidation.CreateRefreshTokenParameters(configuration),
				out _
			);
		}
		catch (Exception e) when (e is SecurityTokenException or ArgumentException)
		{
			throw new LSCoreForbiddenException();
		}

		if (principal.FindFirst(LSCoreAuthClaims.TokenType)?.Value != LSCoreAuthTokenTypes.Refresh)
			throw new LSCoreForbiddenException();

		var identifier = principal.FindFirst(LSCoreAuthClaims.Identifier)?.Value;
		if (string.IsNullOrWhiteSpace(identifier))
			throw new LSCoreForbiddenException();

		try
		{
			return (TEntityIdentifier)
				TypeDescriptor.GetConverter(typeof(TEntityIdentifier)).ConvertFrom(identifier)!;
		}
		catch (Exception)
		{
			throw new LSCoreForbiddenException();
		}
	}

	/// <summary>
	/// Compares the presented refresh token with the persisted one in constant time.
	/// </summary>
	private static bool IsCurrentRefreshToken(string? persistedToken, string presentedToken)
	{
		if (string.IsNullOrEmpty(persistedToken))
			return false;

		return CryptographicOperations.FixedTimeEquals(
			Encoding.UTF8.GetBytes(persistedToken),
			Encoding.UTF8.GetBytes(presentedToken)
		);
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
	/// Generates a JWT token using the provided <paramref name="identifier"/>,
	/// <paramref name="tokenType"/>, <paramref name="audience"/> and
	/// <paramref name="expirationInterval"/>.
	/// </summary>
	/// <param name="identifier">The unique identifier of the user.</param>
	/// <param name="tokenType">
	/// The value of the <see cref="LSCoreAuthClaims.TokenType"/> claim, see
	/// <see cref="LSCoreAuthTokenTypes"/>.
	/// </param>
	/// <param name="audience">The audience the token is issued for.</param>
	/// <param name="expirationInterval">The interval after which the token will expire.</param>
	/// <returns>Returns a string representing the generated JWT token.</returns>
	private string GenerateJwt(
		TEntityIdentifier identifier,
		string tokenType,
		string audience,
		TimeSpan expirationInterval
	)
	{
		var securityKey = new SymmetricSecurityKey(
			Encoding.UTF8.GetBytes(configuration.SecurityKey)
		);
		var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);
		var claims = new[]
		{
			new Claim(JwtRegisteredClaimNames.Sub, identifier!.ToString()!),
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
			new Claim(LSCoreAuthClaims.Identifier, identifier!.ToString()!),
			new Claim(LSCoreAuthClaims.TokenType, tokenType),
		};

		var token = new JwtSecurityToken(
			configuration.Issuer,
			audience,
			claims,
			expires: DateTime.Now.Add(expirationInterval),
			signingCredentials: credentials
		);

		return new JwtSecurityTokenHandler().WriteToken(token);
	}
}
