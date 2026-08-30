using System.Runtime.CompilerServices;

namespace LSCore.Tests;

/// <summary>
/// Process-wide defaults for every test assembly. Linked into all of them by
/// <c>tests/Directory.Build.props</c>, so there is one copy of this decision.
/// </summary>
internal static class TestHostSettings
{
	/// <summary>
	/// Turns off configuration reload-on-change for the whole test process.
	///
	/// <para>
	/// Every host a test builds -- <c>WebApplication.CreateBuilder</c>,
	/// <c>WebApplicationFactory</c>, <c>Host.CreateApplicationBuilder</c> -- registers a
	/// <see cref="System.IO.FileSystemWatcher"/> on <c>appsettings.json</c> so configuration can
	/// reload. Linux caps inotify instances per user at <c>fs.inotify.max_user_instances</c>,
	/// 128 by default, and a full solution run builds well over a thousand hosts across sixteen
	/// test processes running in parallel. The cap is reached partway through and unrelated tests
	/// fail with <c>IOException: The configured user limit (128) on the number of inotify
	/// instances has been reached</c> -- a flake that lands on a different test every run.
	/// </para>
	///
	/// <para>
	/// No test reloads configuration while it runs, so the watchers buy nothing here. This runs as
	/// a module initializer, before xUnit constructs the first test class.
	/// </para>
	/// </summary>
	[ModuleInitializer]
	internal static void Initialize() =>
		Environment.SetEnvironmentVariable("DOTNET_hostBuilder__reloadConfigOnChange", "false");
}
