using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace LSCore.ApiClient.Rest.DependencyInjection;

public static class WebApplicationBuilderExtensions
{
	public static void AddLSCoreApiClientRest<TClient>(
		this WebApplicationBuilder builder,
		LSCoreApiClientRestConfiguration<TClient> configuration
	)
		where TClient : LSCoreApiClient
	{
		ArgumentNullException.ThrowIfNull(configuration);

		builder.Services.AddSingleton(configuration);

		// The configuration is passed explicitly instead of being registered as
		// ILSCoreApiClientRestConfiguration so that every client keeps its own
		// configuration. ActivatorUtilities matches it against a constructor
		// parameter typed either as the interface or as the closed generic.
		builder.Services.AddTransient<TClient>(serviceProvider =>
			ActivatorUtilities.CreateInstance<TClient>(
				serviceProvider,
				serviceProvider.GetRequiredService<LSCoreApiClientRestConfiguration<TClient>>()
			)
		);
	}
}
