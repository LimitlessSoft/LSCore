extern alias ApiClientApp;
extern alias ApiClientBackendApp;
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
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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

/// <summary>
/// The backend half of <c>src/SampleApps/ApiClient</c>, listening on a real Kestrel socket
/// instead of the in-memory server every other sample here is hosted on.
///
/// <para>
/// It has to be a real socket: <c>LSCoreApiClient</c> constructs its own <see cref="HttpClient"/>
/// from the base URL it is configured with, and exposes no handler to swap, so the consumer app
/// can only reach a backend something is actually listening on. The port is left at 0 and read
/// back from the server, so a run never collides with the sample's own 5301 or with another job
/// on the same machine.
/// </para>
/// </summary>
public sealed class ApiClientBackendSampleApp : SampleApp<ApiClientBackendApp::Program>
{
	private IHost? _kestrel;
	private string? _address;

	/// <summary>The address Kestrel bound, e.g. <c>http://127.0.0.1:34517</c>.</summary>
	public string Address
	{
		get
		{
			// Touching Services starts the host, so the address is there by the time it returns.
			_ = Services;
			return _address!;
		}
	}

	protected override IHost CreateHost(IHostBuilder builder)
	{
		// WebApplicationFactory wants the in-memory host it disposes with the factory, so build
		// that first and hand it back; the same builder is then rebuilt as a Kestrel host, which
		// is the one the consumer app talks to.
		var inMemoryHost = builder.Build();

		builder.ConfigureWebHost(web => web.UseKestrel().UseUrls("http://127.0.0.1:0"));
		_kestrel = builder.Build();
		_kestrel.Start();

		_address = _kestrel
			.Services.GetRequiredService<IServer>()
			.Features.Get<IServerAddressesFeature>()!
			.Addresses.First();

		inMemoryHost.Start();
		return inMemoryHost;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
			_kestrel?.Dispose();

		base.Dispose(disposing);
	}
}

/// <summary>
/// The consumer half of <c>src/SampleApps/ApiClient</c>, hosted in memory like the rest. It reads
/// the backend address from configuration, which <see cref="ApiClientSampleApps"/> supplies.
/// </summary>
public sealed class ApiClientConsumerSampleApp : SampleApp<ApiClientApp::Program>;
