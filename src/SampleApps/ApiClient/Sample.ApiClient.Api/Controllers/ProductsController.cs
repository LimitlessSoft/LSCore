using Microsoft.AspNetCore.Mvc;
using Sample.ApiClient.Api.Clients;

namespace Sample.ApiClient.Api.Controllers;

public class ProductsController(
	ProductsApiClient productsApiClient,
	AnonymousProductsApiClient anonymousProductsApiClient
) : ControllerBase
{
	[HttpGet]
	[Route("/products")]
	public async Task<IActionResult> Get() => Ok(await productsApiClient.GetAsync());

	/// <summary>Uses the configured API key, so the backend lets it through.</summary>
	[HttpGet]
	[Route("/products-auth")]
	public async Task<IActionResult> GetAuth() => Ok(await productsApiClient.GetProtectedAsync());

	/// <summary>
	/// No API key on this client, so the backend answers 401 and the client
	/// turns it into an LSCoreUnauthenticatedException.
	/// </summary>
	[HttpGet]
	[Route("/products-auth-anonymous")]
	public async Task<IActionResult> GetAuthAnonymous() =>
		Ok(await anonymousProductsApiClient.GetProtectedAsync());
}
