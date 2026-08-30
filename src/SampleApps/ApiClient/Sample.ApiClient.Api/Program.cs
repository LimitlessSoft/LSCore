using LSCore.ApiClient.Rest;
using LSCore.ApiClient.Rest.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using Sample.ApiClient.Api.Clients;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();

// Sample.ApiClient.Backend.Api has to be running on this address.
const string backendUrl = "http://localhost:5301";

builder.AddLSCoreApiClientRest(
	new LSCoreApiClientRestConfiguration<ProductsApiClient>
	{
		BaseUrl = backendUrl,
		LSCoreApiKey = "ThisIsFirstValidKey",
	}
);

// A second client, with its own configuration, proving the two do not collide.
builder.AddLSCoreApiClientRest(
	new LSCoreApiClientRestConfiguration<AnonymousProductsApiClient> { BaseUrl = backendUrl }
);

var app = builder.Build();
app.UseLSCoreExceptionsHandler();
app.MapControllers();
app.Run();
