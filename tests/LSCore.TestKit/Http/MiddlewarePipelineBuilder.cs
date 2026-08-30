using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LSCore.TestKit.Http;

/// <summary>
/// Spins up a real ASP.NET Core pipeline on <see cref="TestServer"/> with exactly the middleware a
/// test asks for, and a single terminal endpoint. This is the workhorse for the middleware suites:
/// LSCore's auth and exception middleware read <c>context.GetEndpoint()</c> metadata and throw
/// exceptions that only become status codes further out, so they can only be tested honestly
/// against a real pipeline.
///
/// <para>
/// Steps run in the order they are added -- that is the point. Ordering is what most of these
/// tests are about, so nothing is inserted implicitly. In particular <see cref="UseRouting"/> and
/// <see cref="UseEndpoints"/> are explicit, because "auth middleware registered before routing
/// sees no endpoint metadata" is itself a behaviour worth pinning.
/// </para>
///
/// <code>
/// await using var pipeline = await new MiddlewarePipelineBuilder()
///     .ConfigureServices(s => s.AddSingleton&lt;ILSCoreAuthKeyProvider&gt;(new FakeAuthKeyProvider("k")))
///     .Use(app => app.UseLSCoreExceptionsHandler())
///     .UseRouting()
///     .Use(app => app.UseLSCoreAuthKey())
///     .MapGet("/guarded", metadata: new LSCoreAuthAttribute())
///     .UseEndpoints()
///     .StartAsync();
///
/// var response = await pipeline.Client.GetAsync("/guarded");
/// </code>
/// </summary>
public sealed class MiddlewarePipelineBuilder
{
	private readonly List<Action<WebApplicationBuilder>> _builderSteps = [];
	private readonly List<Action<WebApplication>> _pipelineSteps = [];
	private readonly List<Action<WebApplication>> _endpointSteps = [];
	private bool _endpointsMapped;

	/// <summary>Adds services to the container.</summary>
	public MiddlewarePipelineBuilder ConfigureServices(Action<IServiceCollection> configure)
	{
		_builderSteps.Add(builder => configure(builder.Services));
		return this;
	}

	/// <summary>Reaches the whole <see cref="WebApplicationBuilder"/>, for configuration and logging.</summary>
	public MiddlewarePipelineBuilder ConfigureBuilder(Action<WebApplicationBuilder> configure)
	{
		_builderSteps.Add(configure);
		return this;
	}

	/// <summary>Adds a pipeline step at the current position.</summary>
	public MiddlewarePipelineBuilder Use(Action<WebApplication> configure)
	{
		_pipelineSteps.Add(configure);
		return this;
	}

	/// <summary>Adds an inline middleware at the current position.</summary>
	public MiddlewarePipelineBuilder Use(Func<HttpContext, RequestDelegate, Task> middleware)
	{
		_pipelineSteps.Add(app => app.Use(next => context => middleware(context, next)));
		return this;
	}

	/// <summary>
	/// Runs endpoint routing at this position. Middleware added before it sees a null
	/// <c>GetEndpoint()</c>; middleware added after it sees the matched endpoint's metadata.
	/// </summary>
	public MiddlewarePipelineBuilder UseRouting()
	{
		_pipelineSteps.Add(app => app.UseRouting());
		return this;
	}

	/// <summary>
	/// Executes the mapped endpoints at this position. Called automatically at the end of the
	/// pipeline when a test does not place it explicitly.
	/// </summary>
	public MiddlewarePipelineBuilder UseEndpoints()
	{
		_endpointsMapped = true;
		_pipelineSteps.Add(app =>
		{
			foreach (var step in _endpointSteps)
				step(app);
		});
		return this;
	}

	/// <summary>
	/// Maps a terminal endpoint. <paramref name="metadata"/> is attached to it, which is how the
	/// auth middleware is given its <c>[LSCoreAuth]</c>-style attributes.
	/// </summary>
	public MiddlewarePipelineBuilder MapGet(
		string pattern = "/test",
		RequestDelegate? handler = null,
		params object[] metadata
	) => Map(pattern, HttpMethods.Get, handler, metadata);

	public MiddlewarePipelineBuilder MapPost(
		string pattern = "/test",
		RequestDelegate? handler = null,
		params object[] metadata
	) => Map(pattern, HttpMethods.Post, handler, metadata);

	private MiddlewarePipelineBuilder Map(
		string pattern,
		string method,
		RequestDelegate? handler,
		object[] metadata
	)
	{
		handler ??= DefaultHandler;
		_endpointSteps.Add(app =>
		{
			var builder = app.MapMethods(pattern, [method], handler);
			foreach (var item in metadata)
				builder.WithMetadata(item);
		});
		return this;
	}

	/// <summary>Terminal handler used when a test does not supply one. Writes <c>ok</c> with a 200.</summary>
	public static Task DefaultHandler(HttpContext context) => context.Response.WriteAsync("ok");

	/// <summary>Builds the app, starts it and returns a client bound to the in-memory server.</summary>
	public async Task<TestPipeline> StartAsync()
	{
		var builder = WebApplication.CreateBuilder();
		builder.WebHost.UseTestServer();
		builder.Logging.ClearProviders();

		foreach (var step in _builderSteps)
			step(builder);

		var app = builder.Build();

		if (!_endpointsMapped && _endpointSteps.Count > 0)
			UseEndpoints();

		foreach (var step in _pipelineSteps)
			step(app);

		await app.StartAsync();
		return new TestPipeline(app);
	}
}

/// <summary>A started <see cref="MiddlewarePipelineBuilder"/> pipeline and a client for it.</summary>
public sealed class TestPipeline(WebApplication app) : IAsyncDisposable
{
	public WebApplication App { get; } = app;
	public IServiceProvider Services => app.Services;

	/// <summary>
	/// A client whose requests go straight into the pipeline, with no socket in between.
	/// Redirects are not followed, so a 3xx can be asserted as-is.
	/// </summary>
	public HttpClient Client { get; } = app.GetTestClient();

	/// <summary>The <see cref="TestServer"/> behind the client, for building requests by hand.</summary>
	public TestServer Server => (TestServer)app.Services.GetRequiredService<IServer>();

	public async ValueTask DisposeAsync()
	{
		Client.Dispose();
		await App.StopAsync();
		await App.DisposeAsync();
	}
}
