using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LSCore.DependencyInjection.Tests;

/// <summary>
/// Builds the <see cref="IHostApplicationBuilder"/> the scanner runs against.
/// </summary>
internal static class DiTestHost
{
	/// <summary>
	/// A project root name no assembly in the test output directory starts with, so a scan sees
	/// the calling assembly and nothing else. Every dll in the base directory is still passed
	/// through <c>Assembly.LoadFrom</c> -- the prefix only filters what survives afterwards.
	/// </summary>
	internal const string NoMatchingRoot = "ZzzNoAssemblyStartsWithThisPrefix";

	internal static HostApplicationBuilder Create() => Host.CreateEmptyApplicationBuilder(null);

	internal static IServiceCollection Scan(
		string projectRootName = NoMatchingRoot,
		Action<LSCoreDependencyInjectionOptions>? options = null
	)
	{
		var builder = Create();
		builder.AddLSCoreDependencyInjection(projectRootName, options);
		return builder.Services;
	}

	internal static ServiceProvider Provider(
		string projectRootName = NoMatchingRoot,
		Action<LSCoreDependencyInjectionOptions>? options = null
	) => Scan(projectRootName, options).BuildServiceProvider();
}
