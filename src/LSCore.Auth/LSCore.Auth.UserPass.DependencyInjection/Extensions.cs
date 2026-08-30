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
					}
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

	public static void UseLSCoreAuthUserPass<TEntityIdentifier>(this WebApplication app)
	{
		app.UseAuthentication();
		app.UseMiddleware<LSCoreAuthUserPassMiddleware<TEntityIdentifier>>();
	}
}
