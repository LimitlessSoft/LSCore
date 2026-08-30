using System.Security.Claims;
using LSCore.Auth.Contracts;
using LSCore.Auth.Key.Contracts;
using LSCore.Exceptions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LSCore.Auth.Key.DependencyInjection;

public class LSCoreAuthKeyMiddleware(
	RequestDelegate next,
	ILogger<LSCoreAuthKeyMiddleware> logger,
	LSCoreAuthKeyConfiguration configuration
)
{
	public async Task Invoke(HttpContext context)
	{
		// If the request is already authenticated, then we can skip the rest of the middleware
		if (context.User.Identity?.IsAuthenticated == true)
		{
			await next(context);
			return;
		}

		var shouldVerify = configuration.AuthAll;
		if (!shouldVerify) // If we don't need to authorize all requests, check if the current endpoint requires authorization
			shouldVerify = context.GetEndpoint()?.Metadata.GetMetadata<LSCoreAuthAttribute>() != null;

		if (!shouldVerify)
		{
			await next(context);
			return;
		}

		var apiKey = context.Request.Headers[LSCoreAuthKeyHeaders.KeyCustomHeader].FirstOrDefault();
		// If no API key is provided, then the request is unauthenticated and there is nothing to validate
		if (string.IsNullOrWhiteSpace(apiKey))
		{
			if (configuration.BreakOnFailedAuth)
				throw new LSCoreUnauthenticatedException();

			await next(context);
			return;
		}

		// Left for backward compatibility
		if (configuration.ValidKeys != null)
		{
			if (!configuration.ValidKeys.Contains(apiKey))
			{
				if (configuration.BreakOnFailedAuth)
					throw new LSCoreUnauthenticatedException();
			}
			else
			{
				context.User = new ClaimsPrincipal(new ClaimsIdentity("ApiKey"));
			}
		}
		else if (!GetAuthKeyProvider(context).IsValidKey(apiKey))
		{
			if (configuration.BreakOnFailedAuth)
				throw new LSCoreUnauthenticatedException();
		}
		else
		{
			context.User = new ClaimsPrincipal(new ClaimsIdentity("ApiKey"));
		}
		await next(context);
	}

	private static ILSCoreAuthKeyProvider GetAuthKeyProvider(HttpContext context) =>
		context.RequestServices.GetService<ILSCoreAuthKeyProvider>()
		?? throw new InvalidOperationException(
			$"No {nameof(ILSCoreAuthKeyProvider)} is registered. "
				+ "Call builder.AddLSCoreAuthKey<T>() before app.UseLSCoreAuthKey()."
		);
}
