using LSCore.ApiClient.Rest;
using LSCore.ApiClient.Rest.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using Sample.ApiClient.Api.Clients;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();

// Sample.ApiClient.Backend.Api has to be running on this address. The default is the port its
// launch profile uses; the integration tests override it, because the backend they start binds a
// free port rather than a fixed one.
var backendUrl = builder.Configuration["BackendUrl"] ?? "http://localhost:5301";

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

// Exists so the integration tests can reference this app's entry point.
public partial class Program { }
