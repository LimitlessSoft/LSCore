using LSCore.ApiClient.Rest;

namespace Sample.ApiClient.Api.Clients;

/// <summary>
/// A second client against the same backend, registered without an API key.
/// Each registered client keeps its own configuration, so this one stays
/// anonymous while <see cref="ProductsApiClient"/> sends the key.
/// </summary>
public class AnonymousProductsApiClient(ILSCoreApiClientRestConfiguration configuration)
	: LSCoreApiClient(configuration)
{
	public async Task<string> GetProtectedAsync()
	{
		var response = await _httpClient.GetAsync("/products-auth");
		HandleStatusCode(response);
		return await response.Content.ReadAsStringAsync();
	}
}
