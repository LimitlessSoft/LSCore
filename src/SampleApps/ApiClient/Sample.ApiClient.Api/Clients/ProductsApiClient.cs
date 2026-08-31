using LSCore.ApiClient.Rest;

namespace Sample.ApiClient.Api.Clients;

/// <summary>
/// A client declared the natural way: the constructor takes the
/// <see cref="ILSCoreApiClientRestConfiguration"/> the base class asks for.
/// </summary>
public class ProductsApiClient(ILSCoreApiClientRestConfiguration configuration)
	: LSCoreApiClient(configuration)
{
	public async Task<string> GetAsync()
	{
		var response = await _httpClient.GetAsync("/products");
		HandleStatusCode(response);
		return await response.Content.ReadAsStringAsync();
	}

	public async Task<string> GetProtectedAsync()
	{
		var response = await _httpClient.GetAsync("/products-auth");
		HandleStatusCode(response);
		return await response.Content.ReadAsStringAsync();
	}
}
