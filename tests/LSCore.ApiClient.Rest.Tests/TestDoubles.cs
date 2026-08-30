using System.Net;
using LSCore.TestKit.Http;

namespace LSCore.ApiClient.Rest.Tests;

/// <summary>
/// Exposes the protected surface of <see cref="LSCoreApiClient"/> so the base constructor's
/// effect on the underlying <see cref="HttpClient"/> and the result of
/// <c>HandleStatusCode</c> can be asserted from outside the type.
/// </summary>
public class TestApiClient(ILSCoreApiClientRestConfiguration configuration)
	: LSCoreApiClient(configuration)
{
	public HttpClient HttpClient => _httpClient;

	public void Handle(HttpResponseMessage? response) => HandleStatusCode(response);
}

/// <summary>A client declared the natural way, taking the configuration interface.</summary>
public class InterfaceConfigurationClient(ILSCoreApiClientRestConfiguration configuration)
	: LSCoreApiClient(configuration)
{
	public HttpClient HttpClient => _httpClient;
}

/// <summary>A client taking the closed generic configuration instead of the interface.</summary>
public class ClosedGenericConfigurationClient(
	LSCoreApiClientRestConfiguration<ClosedGenericConfigurationClient> configuration
) : LSCoreApiClient(configuration)
{
	public HttpClient HttpClient => _httpClient;
}

/// <summary>A second client, used to prove two registrations keep separate configurations.</summary>
public class SecondaryClient(ILSCoreApiClientRestConfiguration configuration)
	: LSCoreApiClient(configuration)
{
	public HttpClient HttpClient => _httpClient;
}

public interface IClientCollaborator
{
	string Name { get; }
}

/// <summary>
/// A client with a collaborator alongside the configuration, so the registration is shown to
/// resolve the rest of the constructor from the container rather than only the configuration.
/// </summary>
public class CollaboratorTakingClient(
	ILSCoreApiClientRestConfiguration configuration,
	IClientCollaborator collaborator
) : LSCoreApiClient(configuration)
{
	public IClientCollaborator Collaborator => collaborator;
}

/// <summary>
/// Drives <see cref="HttpClientExtensions.GetAsJsonAsync"/> through a
/// <see cref="RecordingHttpMessageHandler"/> and hands back the path and query the client
/// actually put on the wire. The conversion itself is private, so this is the only way to
/// observe it — and it has the happy side effect of testing it end to end.
/// </summary>
internal static class QueryStringProbe
{
	public const string BaseAddress = "https://api.test/";

	public static async Task<string> PathAndQueryAsync(
		object parameters,
		string requestUri = "/items"
	)
	{
		var handler = RecordingHttpMessageHandler.RespondingWith(HttpStatusCode.OK);
		using var client = new HttpClient(handler) { BaseAddress = new Uri(BaseAddress) };

		await client.GetAsJsonAsync(requestUri, parameters);

		return handler.LastRequest.RequestUri!.PathAndQuery;
	}
}
