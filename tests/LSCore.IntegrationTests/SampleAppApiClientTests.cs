using System.Net;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// Starts both halves of <c>src/SampleApps/ApiClient</c> and connects them: the backend binds a
/// real port, and the consumer is told about it through the <c>BackendUrl</c> setting its
/// <c>Program.cs</c> reads.
///
/// <para>
/// The setting travels as an environment variable rather than through
/// <c>ConfigureAppConfiguration</c>, because the consumer reads it while composing its own
/// builder -- before anything a <see cref="Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory{TEntryPoint}"/>
/// contributes has been applied. No other app in the suite reads that name, so setting it for the
/// process does not reach anyone else.
/// </para>
/// </summary>
public sealed class ApiClientSampleApps : IDisposable
{
	private const string BackendUrlSetting = "BackendUrl";

	private readonly ApiClientBackendSampleApp _backend = new();
	private readonly string? _previousBackendUrl = Environment.GetEnvironmentVariable(
		BackendUrlSetting
	);

	public ApiClientSampleApps()
	{
		Environment.SetEnvironmentVariable(BackendUrlSetting, _backend.Address);
		Consumer = new ApiClientConsumerSampleApp();
	}

	public ApiClientConsumerSampleApp Consumer { get; }

	/// <summary>The address the consumer was pointed at, for tests that assert the wiring itself.</summary>
	public string BackendAddress => _backend.Address;

	public void Dispose()
	{
		Consumer.Dispose();
		_backend.Dispose();
		Environment.SetEnvironmentVariable(BackendUrlSetting, _previousBackendUrl);
	}
}

/// <summary>
/// <c>src/SampleApps/ApiClient</c> end to end: a request to the consumer travels through
/// <c>LSCoreApiClient</c> over a real socket to the backend, which is guarded by
/// <c>UseLSCoreAuthKey</c>. These are the only samples in the suite that talk to each other, and
/// the only ones whose backend is not the in-memory server.
/// </summary>
public class SampleAppApiClientTests : IClassFixture<ApiClientSampleApps>
{
	private readonly HttpClient _client;

	public SampleAppApiClientTests(ApiClientSampleApps apps) =>
		_client = apps.Consumer.CreateClient();

	[Fact]
	public async Task Unprotected_backend_route_is_reached_through_the_configured_client()
	{
		var response = await _client.Get("/products");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe("Here is some data");
	}

	[Fact]
	public async Task Configured_api_key_travels_to_the_backend_and_opens_the_guarded_route()
	{
		var response = await _client.Get("/products-auth");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe("Here is some protected data");
	}

	/// <summary>
	/// The second client is registered without a key, which is the point of the sample: each
	/// registration keeps its own configuration. The backend answers 401, the client turns that
	/// into an <c>LSCoreUnauthenticatedException</c>, and the consumer's exception handler turns
	/// that back into a 401 -- so the status survives both hops.
	/// </summary>
	[Fact]
	public async Task Client_registered_without_a_key_surfaces_the_backend_401()
	{
		var response = await _client.Get("/products-auth-anonymous");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}
}
