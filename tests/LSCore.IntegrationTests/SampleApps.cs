extern alias AuthCombinedApp;
extern alias AuthKeyApp;
extern alias AuthKeyProviderApp;
extern alias AuthPermissionApp;
extern alias AuthRoleApp;
extern alias AuthUserPassApp;
extern alias MapperApp;
extern alias SortAndPageApp;
extern alias ValidationApp;
extern alias ValidationWithRepositoryApp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LSCore.IntegrationTests;

/// <summary>
/// Hosts one of the applications under <c>src/SampleApps</c> in memory, exactly as it is written
/// -- no configuration overrides, because every sample carries its own signing key and data. The
/// only change is that the host's log providers are dropped, so a run of this suite does not bury
/// the test output in request logs.
///
/// <para>
/// Each sample declares <c>public partial class Program</c> in the global namespace, so the
/// project references that reach them are aliased and the alias is named only here.
/// </para>
/// </summary>
public abstract class SampleApp<TEntryPoint> : WebApplicationFactory<TEntryPoint>
	where TEntryPoint : class
{
	protected override void ConfigureWebHost(IWebHostBuilder builder) =>
		builder.ConfigureLogging(logging => logging.ClearProviders());

	/// <summary>
	/// The provider this app assigned to <c>Container.ServiceProvider</c> when it started -- the
	/// root scope, rather than the <c>ServiceProvider</c> that <see cref="Services"/> hands back.
	/// A test re-points the process-global container at it, since the app that started last owns
	/// that static.
	/// </summary>
	public IServiceProvider RootProvider() => Services.GetRequiredService<IServiceProvider>();
}

public sealed class AuthUserPassSampleApp : SampleApp<AuthUserPassApp::Program>;

public sealed class AuthRoleSampleApp : SampleApp<AuthRoleApp::Program>;

public sealed class AuthPermissionSampleApp : SampleApp<AuthPermissionApp::Program>;

public sealed class AuthKeySampleApp : SampleApp<AuthKeyApp::Program>;

public sealed class AuthKeyProviderSampleApp : SampleApp<AuthKeyProviderApp::Program>;

public sealed class AuthCombinedSampleApp : SampleApp<AuthCombinedApp::Program>;

public sealed class ValidationSampleApp : SampleApp<ValidationApp::Program>;

public sealed class ValidationWithRepositorySampleApp
	: SampleApp<ValidationWithRepositoryApp::Program>;

public sealed class MapperSampleApp : SampleApp<MapperApp::Program>;

public sealed class SortAndPageSampleApp : SampleApp<SortAndPageApp::Program>;
