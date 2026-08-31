using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LSCore.Auth.Key.Contracts;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// Wrappers over <see cref="HttpClient"/> that attach the credentials the LSCore middleware reads
/// and pass the test's cancellation token, so a request stays one line and the suite carries no
/// uncancellable awaits.
/// </summary>
internal static class TestHttp
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public static Task<HttpResponseMessage> Get(
		this HttpClient client,
		string url,
		string? bearer = null,
		string? key = null
	) => client.SendAsync(Request(HttpMethod.Get, url, bearer, key), Token);

	public static Task<HttpResponseMessage> PostJson(
		this HttpClient client,
		string url,
		object body,
		string? bearer = null,
		string? key = null
	)
	{
		var request = Request(HttpMethod.Post, url, bearer, key);
		request.Content = JsonContent.Create(body);
		return client.SendAsync(request, Token);
	}

	public static HttpRequestMessage Request(
		HttpMethod method,
		string url,
		string? bearer = null,
		string? key = null
	)
	{
		var request = new HttpRequestMessage(method, url);

		if (bearer != null)
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

		if (key != null)
			request.Headers.Add(LSCoreAuthKeyHeaders.KeyCustomHeader, key);

		return request;
	}

	public static Task<string> Body(this HttpResponseMessage response) =>
		response.Content.ReadAsStringAsync(Token);

	/// <summary>The response body parsed as JSON, detached from the document so it outlives it.</summary>
	public static async Task<JsonElement> Json(this HttpResponseMessage response) =>
		JsonDocument.Parse(await response.Body()).RootElement.Clone();
}
