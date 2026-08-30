using System.Security.Claims;
using LSCore.Auth.Key.Contracts;
using LSCore.Auth.Key.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LSCore.Auth.Key.Tests;

/// <summary>
/// The pipeline every test in this suite runs against: exception handler, routing, the key
/// middleware, endpoints. That order is the documented one -- the handler has to be outermost for
/// <c>LSCoreUnauthenticatedException</c> to become a 401, and routing has to run first for the
/// middleware to see the endpoint's <c>[LSCoreAuth]</c> metadata.
/// </summary>
internal static class AuthKeyTestPipeline
{
	public const string ValidKey = "valid-key";
	public const string Path = "/test";

	/// <summary>The ambient test cancellation token, so no call omits one.</summary>
	public static CancellationToken Token => TestContext.Current.CancellationToken;

	public static LSCoreAuthKeyConfiguration Configuration(
		bool authAll = false,
		bool breakOnFailedAuth = true
	) => new() { AuthAll = authAll, BreakOnFailedAuth = breakOnFailedAuth };

	public static MiddlewarePipelineBuilder Build(
		LSCoreAuthKeyConfiguration configuration,
		ILSCoreAuthKeyProvider? provider = null,
		object[]? endpointMetadata = null,
		RequestDelegate? handler = null,
		Action<HttpContext>? beforeAuth = null,
		Action<WebApplicationBuilder>? configureBuilder = null
	)
	{
		var builder = new MiddlewarePipelineBuilder().ConfigureServices(services =>
		{
			services.AddSingleton(configuration);
			if (provider != null)
				services.AddSingleton(provider);
		});

		if (configureBuilder != null)
			builder.ConfigureBuilder(configureBuilder);

		builder.Use(app => app.UseLSCoreExceptionsHandler()).UseRouting();

		if (beforeAuth != null)
			builder.Use(
				(context, next) =>
				{
					beforeAuth(context);
					return next(context);
				}
			);

		return builder
			.Use(app => app.UseLSCoreAuthKey())
			.MapGet(Path, handler, endpointMetadata ?? [])
			.UseEndpoints();
	}

	public static Task<HttpResponseMessage> Get(this HttpClient client, string path = Path) =>
		client.GetAsync(path, Token);

	public static Task<string> ReadBody(this HttpResponseMessage response) =>
		response.Content.ReadAsStringAsync(Token);

	/// <summary>Sends a request carrying the key header, added unvalidated so empty and whitespace values survive.</summary>
	public static Task<HttpResponseMessage> GetWithKey(
		this HttpClient client,
		string key,
		string path = Path,
		string headerName = LSCoreAuthKeyHeaders.KeyCustomHeader
	)
	{
		var request = new HttpRequestMessage(HttpMethod.Get, path);
		request.Headers.TryAddWithoutValidation(headerName, key);
		return client.SendAsync(request, Token);
	}
}

/// <summary>
/// Terminal handler that records the <see cref="ClaimsPrincipal"/> the middleware left behind, so
/// a test can assert the exact shape of the identity instead of inferring it from a status code.
/// </summary>
internal sealed class UserCapture
{
	public ClaimsPrincipal? User { get; private set; }
	public bool Reached { get; private set; }

	public Task Handle(HttpContext context)
	{
		User = context.User;
		Reached = true;
		return context.Response.WriteAsync("ok");
	}
}
