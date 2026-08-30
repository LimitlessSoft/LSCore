using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Http;
using LSCore.TestKit.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace LSCore.Exceptions.Tests;

/// <summary>
/// Builds the pipeline every test in this suite starts from: the exception handler outermost,
/// optionally with a capturing logger attached.
/// </summary>
internal static class ExceptionPipeline
{
	/// <summary>
	/// A pipeline with <c>UseLSCoreExceptionsHandler</c> as the first (outermost) step. Pass
	/// <paramref name="logs"/> to assert on what the middleware wrote, and raise
	/// <paramref name="minimumLevel"/> past the host default of Information to see its Debug entries.
	/// </summary>
	public static MiddlewarePipelineBuilder Handling(
		CapturingLoggerProvider? logs = null,
		LogLevel minimumLevel = LogLevel.Information
	)
	{
		var builder = new MiddlewarePipelineBuilder();

		if (logs is not null)
			builder.ConfigureBuilder(b =>
			{
				b.Logging.SetMinimumLevel(minimumLevel);
				b.Logging.AddProvider(logs);
			});

		return builder.Use(app => app.UseLSCoreExceptionsHandler());
	}

	/// <summary>Adds a terminal middleware that throws <paramref name="exception"/>.</summary>
	public static MiddlewarePipelineBuilder Throwing(
		this MiddlewarePipelineBuilder builder,
		Exception exception
	) => builder.Use((HttpContext _, RequestDelegate _) => throw exception);

	/// <summary>Everything the middleware itself logged, ignoring the host's own request logging.</summary>
	public static IReadOnlyList<LogEntry> MiddlewareEntries(this CapturingLoggerProvider logs) =>
		[.. logs.For<LSCoreExceptionsHandleMiddleware>()];
}
