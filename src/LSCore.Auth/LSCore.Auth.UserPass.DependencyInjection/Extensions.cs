using System.Text;
using LSCore.Auth.Contracts;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.UserPass.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace LSCore.Auth.UserPass.DependencyInjection;

public static class Extensions
{
	public static void AddLSCoreAuthUserPass<
		TEntityIdentifier,
		TAuthPasswordManager,
		TLSCoreIdentityRepository
	>(this WebApplicationBuilder builder, LSCoreAuthUserPassConfiguration configuration)
		where TAuthPasswordManager : class, ILSCoreAuthUserPassManager<TEntityIdentifier>
		where TLSCoreIdentityRepository : class,
			ILSCoreAuthUserPassIdentityEntityRepository<TEntityIdentifier>
	{
		ValidateConfiguration(configuration);

		builder.Services.AddScoped<LSCoreAuthContextEntity<TEntityIdentifier>>();
		builder.Services.AddSingleton(configuration);
		builder
			.Services.AddAuthentication()
			.AddJwtBearer(options =>
			{
				options.TokenValidationParameters =
					LSCoreAuthUserPassTokenValidation.CreateAccessTokenParameters(configuration);
				options.Events = new JwtBearerEvents
				{
					// Refresh tokens are signed by the same key, so the token type is verified
					// explicitly to keep a refresh token from being used as a bearer credential.
					OnTokenValidated = context =>
					{
						var tokenType = context
							.Principal?.FindFirst(LSCoreAuthClaims.TokenType)
							?.Value;
						if (tokenType != LSCoreAuthTokenTypes.Access)
							context.Fail(
								new SecurityTokenException(
									$"Token is not an access token ({LSCoreAuthClaims.TokenType} is '{tokenType ?? "missing"}')."
								)
							);

						return Task.CompletedTask;
					},
				};
			});
		builder.Services.AddAuthorization();
		builder.Services.AddScoped<
			ILSCoreAuthUserPassManager<TEntityIdentifier>,
			TAuthPasswordManager
		>();
		builder.Services.AddScoped<
			ILSCoreAuthUserPassIdentityEntityRepository<TEntityIdentifier>,
			TLSCoreIdentityRepository
		>();
	}

	/// <summary>
	/// Rejects a configuration that would only fail on the first login, so the mistake surfaces
	/// as a startup error naming the setting instead of as an opaque <c>IDX10653</c> (or a token
	/// that fails its own validation) once the application is deployed.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// Thrown if the security key is too short for HS256, or the issuer or audience is empty.
	/// </exception>
	private static void ValidateConfiguration(LSCoreAuthUserPassConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(configuration);

		const int minKeyBytes = LSCoreAuthUserPassConfiguration.MinSecurityKeyBytes;
		var keyBytes = string.IsNullOrWhiteSpace(configuration.SecurityKey)
			? 0
			: Encoding.UTF8.GetByteCount(configuration.SecurityKey);

		if (keyBytes < minKeyBytes)
			throw new ArgumentException(
				$"{nameof(LSCoreAuthUserPassConfiguration)}.{nameof(LSCoreAuthUserPassConfiguration.SecurityKey)} "
					+ $"is {keyBytes} bytes long; HS256 signing requires at least {minKeyBytes} bytes "
					+ $"({minKeyBytes * 8} bits).",
				nameof(configuration)
			);

		if (string.IsNullOrWhiteSpace(configuration.Issuer))
			throw new ArgumentException(
				$"{nameof(LSCoreAuthUserPassConfiguration)}.{nameof(LSCoreAuthUserPassConfiguration.Issuer)} "
					+ "must not be empty; tokens are validated against it.",
				nameof(configuration)
			);

		if (string.IsNullOrWhiteSpace(configuration.Audience))
			throw new ArgumentException(
				$"{nameof(LSCoreAuthUserPassConfiguration)}.{nameof(LSCoreAuthUserPassConfiguration.Audience)} "
					+ "must not be empty; tokens are validated against it.",
				nameof(configuration)
			);
	}

	public static void UseLSCoreAuthUserPass<TEntityIdentifier>(this WebApplication app)
	{
		app.UseAuthentication();
		app.UseMiddleware<LSCoreAuthUserPassMiddleware<TEntityIdentifier>>();
	}
}
