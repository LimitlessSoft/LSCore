using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace LSCore.Auth.UserPass.Contracts;

/// <summary>
/// Single source of truth for how LSCore.Auth.UserPass tokens are validated. Used both by the
/// bearer authentication handler and by the refresh flow, so the two can never drift apart.
/// </summary>
public static class LSCoreAuthUserPassTokenValidation
{
	/// <summary>
	/// Parameters validating an access token, i.e. a token usable as a bearer credential.
	/// </summary>
	public static TokenValidationParameters CreateAccessTokenParameters(
		LSCoreAuthUserPassConfiguration configuration
	) => Create(configuration, configuration.Audience);

	/// <summary>
	/// Parameters validating a refresh token. These accept the refresh audience only, so an
	/// access token cannot be exchanged for a new token pair.
	/// </summary>
	public static TokenValidationParameters CreateRefreshTokenParameters(
		LSCoreAuthUserPassConfiguration configuration
	) => Create(configuration, configuration.RefreshAudience);

	private static TokenValidationParameters Create(
		LSCoreAuthUserPassConfiguration configuration,
		string audience
	) =>
		new()
		{
			ValidIssuer = configuration.Issuer,
			ValidAudience = audience,
			IssuerSigningKey = new SymmetricSecurityKey(
				Encoding.UTF8.GetBytes(configuration.SecurityKey)
			),
			RequireExpirationTime = true,
			ClockSkew = configuration.TokenSkew,
			ValidateIssuer = true,
			ValidateAudience = true,
			ValidateLifetime = true,
			ValidateIssuerSigningKey = true,
		};
}
