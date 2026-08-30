using LSCore.TestKit.Logging;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.Debug;
using Shouldly;
using Xunit;

namespace LSCore.Logging.Tests;

/// <summary>
/// AddLSCoreLogging is three lines, and all of its behaviour is in what it does *not* do: it never
/// clears, never filters, and never replaces what the host already configured.
/// </summary>
public class AddLSCoreLoggingTests
{
	private static IReadOnlyList<ServiceDescriptor> ProviderDescriptors(
		WebApplicationBuilder builder
	) => builder.Services.Where(x => x.ServiceType == typeof(ILoggerProvider)).ToList();

	private static IReadOnlyList<Type> ProviderTypes(WebApplicationBuilder builder) =>
		ProviderDescriptors(builder)
			.Select(x => x.ImplementationType ?? x.ImplementationInstance!.GetType())
			.ToList();

	[Fact]
	public void AddLSCoreLogging_registers_the_console_and_debug_providers()
	{
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();

		builder.AddLSCoreLogging();

		ProviderTypes(builder)
			.ShouldBe(
				[typeof(ConsoleLoggerProvider), typeof(DebugLoggerProvider)],
				ignoreOrder: true
			);
	}

	[Fact]
	public void AddLSCoreLogging_returns_the_builders_own_logging_builder()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreLogging().ShouldBeSameAs(builder.Logging);
	}

	[Fact]
	public void AddLSCoreLogging_return_value_can_be_chained_onto()
	{
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		var capturing = new CapturingLoggerProvider();

		builder.AddLSCoreLogging().AddProvider(capturing);

		ProviderDescriptors(builder).Select(x => x.ImplementationInstance).ShouldContain(capturing);
	}

	[Fact]
	public void AddLSCoreLogging_called_twice_does_not_duplicate_the_providers()
	{
		// Nothing in AddLSCoreLogging guards against a second call, but nothing needs to: AddConsole
		// and AddDebug both register through TryAddEnumerable, which de-duplicates on
		// (service type, implementation type). The second call is a no-op, so log output is not
		// doubled.
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();

		builder.AddLSCoreLogging();
		builder.AddLSCoreLogging();

		ProviderTypes(builder)
			.ShouldBe(
				[typeof(ConsoleLoggerProvider), typeof(DebugLoggerProvider)],
				ignoreOrder: true
			);
	}

	[Fact]
	public void AddLSCoreLogging_does_not_clear_a_provider_the_host_already_registered()
	{
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		var capturing = new CapturingLoggerProvider();
		builder.Logging.AddProvider(capturing);

		builder.AddLSCoreLogging();

		ProviderDescriptors(builder).Select(x => x.ImplementationInstance).ShouldContain(capturing);
	}

	[Fact]
	public void AddLSCoreLogging_keeps_the_host_default_providers()
	{
		// The WebApplicationBuilder defaults are already in the collection before LSCore touches
		// it, and they all survive -- AddLSCoreLogging only ever adds.
		var builder = WebApplication.CreateBuilder();
		var before = ProviderTypes(builder);

		builder.AddLSCoreLogging();

		before.ShouldBeSubsetOf(ProviderTypes(builder));
	}

	[Fact]
	public void AddLSCoreLogging_does_not_lower_a_minimum_level_the_host_set()
	{
		// No SetMinimumLevel and no filter of its own, so host configuration still decides what is
		// written.
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.Logging.SetMinimumLevel(LogLevel.Warning);

		builder.AddLSCoreLogging();

		using var services = builder.Services.BuildServiceProvider();
		var logger = services.GetRequiredService<ILogger<AddLSCoreLoggingTests>>();

		logger.IsEnabled(LogLevel.Information).ShouldBeFalse();
		logger.IsEnabled(LogLevel.Warning).ShouldBeTrue();
	}

	[Fact]
	public void AddLSCoreLogging_does_not_raise_a_minimum_level_the_host_set()
	{
		var builder = WebApplication.CreateBuilder();
		builder.Logging.ClearProviders();
		builder.Logging.SetMinimumLevel(LogLevel.Trace);

		builder.AddLSCoreLogging();

		using var services = builder.Services.BuildServiceProvider();

		services
			.GetRequiredService<ILogger<AddLSCoreLoggingTests>>()
			.IsEnabled(LogLevel.Trace)
			.ShouldBeTrue();
	}
}
