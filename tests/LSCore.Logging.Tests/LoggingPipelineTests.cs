using LSCore.TestKit.Http;
using LSCore.TestKit.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.Debug;
using Shouldly;
using Xunit;

namespace LSCore.Logging.Tests;

/// <summary>
/// The service-collection assertions prove what was registered; these prove it is actually wired
/// up, by writing through a resolved <c>ILogger&lt;T&gt;</c> inside a running pipeline and reading
/// the message back out of a provider.
/// </summary>
public class LoggingPipelineTests
{
	private static Task<TestPipeline> StartAsync(
		CapturingLoggerProvider capturing,
		RequestDelegate handler,
		LogLevel? minimumLevel = null
	) =>
		new MiddlewarePipelineBuilder()
			.ConfigureBuilder(builder =>
			{
				// MiddlewarePipelineBuilder clears providers before this runs, so the capturing
				// provider and whatever AddLSCoreLogging adds are the only ones present.
				builder.Logging.AddProvider(capturing);

				if (minimumLevel is not null)
					builder.Logging.SetMinimumLevel(minimumLevel.Value);

				builder.AddLSCoreLogging();
			})
			.UseRouting()
			.MapGet("/log", handler)
			.UseEndpoints()
			.StartAsync();

	[Fact]
	public async Task A_message_written_through_a_resolved_ILogger_reaches_a_registered_provider()
	{
		var capturing = new CapturingLoggerProvider();

		await using var pipeline = await StartAsync(
			capturing,
			context =>
			{
				context
					.RequestServices.GetRequiredService<ILogger<LoggingPipelineTests>>()
					.LogWarning("handled {Path}", context.Request.Path.Value);

				return context.Response.WriteAsync("ok");
			}
		);

		(await pipeline.Client.GetAsync("/log")).EnsureSuccessStatusCode();

		var entry = capturing.For<LoggingPipelineTests>().ShouldHaveSingleItem();
		entry.Level.ShouldBe(LogLevel.Warning);
		entry.Message.ShouldBe("handled /log");
	}

	[Fact]
	public async Task AddLSCoreLogging_puts_the_console_and_debug_providers_into_the_running_app()
	{
		var capturing = new CapturingLoggerProvider();

		await using var pipeline = await StartAsync(
			capturing,
			MiddlewarePipelineBuilder.DefaultHandler
		);

		var providers = pipeline
			.Services.GetServices<ILoggerProvider>()
			.Select(x => x.GetType())
			.ToList();

		providers.ShouldContain(typeof(ConsoleLoggerProvider));
		providers.ShouldContain(typeof(DebugLoggerProvider));
	}

	[Fact]
	public async Task AddLSCoreLogging_leaves_the_host_minimum_level_in_charge()
	{
		// AddLSCoreLogging adds providers but never a filter, so a host minimum level set either
		// side of it still governs what the providers ever see.
		var capturing = new CapturingLoggerProvider();

		await using var pipeline = await StartAsync(
			capturing,
			context =>
			{
				var logger = context.RequestServices.GetRequiredService<
					ILogger<LoggingPipelineTests>
				>();
				logger.LogInformation("information");
				logger.LogWarning("warning");
				logger.LogError("error");

				return context.Response.WriteAsync("ok");
			},
			LogLevel.Error
		);

		(await pipeline.Client.GetAsync("/log")).EnsureSuccessStatusCode();

		capturing.For<LoggingPipelineTests>().Select(x => x.Message).ShouldBe(["error"]);
	}
}
