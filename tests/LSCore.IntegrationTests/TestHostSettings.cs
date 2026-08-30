using System.Runtime.CompilerServices;

namespace LSCore.IntegrationTests;

internal static class TestHostSettings
{
	/// <summary>
	/// Every sample app and every hand-built pipeline here builds a real host, and each host puts
	/// a file watcher on its configuration files. Dozens of them in one run exhaust the machine's
	/// inotify instances on Linux, and host startup then fails with an IOException that has
	/// nothing to do with the test. Nothing in this suite rewrites configuration while it runs, so
	/// reloading is turned off for the whole assembly before the first host exists.
	/// </summary>
	[ModuleInitializer]
	internal static void DisableConfigurationReloading() =>
		Environment.SetEnvironmentVariable("DOTNET_hostBuilder__reloadConfigOnChange", "false");
}
