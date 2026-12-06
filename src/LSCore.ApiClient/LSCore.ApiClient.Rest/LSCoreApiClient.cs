using System.Net;
using LSCore.Auth.Key.Contracts;
using LSCore.Exceptions;

namespace LSCore.ApiClient.Rest;

public abstract class LSCoreApiClient
{
	/// <summary>
	/// One connection pool for every client. Clients are registered as transient and nothing
	/// disposes them, so a handler per instance would leak sockets; a shared handler with a bounded
	/// connection lifetime reuses connections and still picks up DNS changes. Cookies are off so
	/// that no client can see another's.
	/// </summary>
	private static readonly SocketsHttpHandler SharedHandler = new()
	{
		PooledConnectionLifetime = TimeSpan.FromMinutes(2),
		UseCookies = false,
	};

	// The HttpClient itself is cheap and per instance (its base address and default headers are
	// per client); disposeHandler: false keeps the shared handler alive when one is disposed.
	protected readonly HttpClient _httpClient = new(SharedHandler, disposeHandler: false);

	public LSCoreApiClient(ILSCoreApiClientRestConfiguration configuration)
	{
		_httpClient.BaseAddress = new Uri(configuration.BaseUrl);
		if (!string.IsNullOrWhiteSpace(configuration.LSCoreApiKey))
			_httpClient.DefaultRequestHeaders.Add(
				LSCoreAuthKeyHeaders.KeyCustomHeader,
				configuration.LSCoreApiKey
			);
	}

	protected void HandleStatusCode(HttpResponseMessage? response)
	{
		if (response == null)
			throw new LSCoreBadRequestException("Response is null.");

		if (response.IsSuccessStatusCode)
			return;

		switch (response.StatusCode)
		{
			case HttpStatusCode.BadRequest:
				throw new LSCoreBadRequestException("Microservice API returned bad request.");
			case HttpStatusCode.Unauthorized:
				throw new LSCoreUnauthenticatedException();
			case HttpStatusCode.Forbidden:
				throw new LSCoreForbiddenException();
			case HttpStatusCode.NotFound:
				throw new LSCoreNotFoundException();
			default:
				throw new LSCoreInternalException(
					$"Microservice API returned unhandled status code {(int)response.StatusCode}."
				);
		}
	}
}
