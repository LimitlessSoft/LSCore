using LSCore.TestKit.Logging;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace LSCore.Exceptions.Tests;

public class LoggingTests
{
	[Fact]
	public async Task Invoke_unmapped_exception_logs_an_error_with_the_exception_attached()
	{
		var logs = new CapturingLoggerProvider();
		var exception = new InvalidOperationException("the database is on fire");

		await using var pipeline = await ExceptionPipeline
			.Handling(logs)
			.Throwing(exception)
			.StartAsync();

		await pipeline.Client.GetAsync("/test");

		var entry = logs.MiddlewareEntries().ShouldHaveSingleItem();
		entry.Level.ShouldBe(LogLevel.Error);
		entry.Message.ShouldBe("the database is on fire");
		entry.Exception.ShouldBeSameAs(exception);
	}

	[Fact]
	public async Task Invoke_internal_exception_logs_the_message_it_refuses_to_return()
	{
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs)
			.Throwing(new LSCoreInternalException("internal detail"))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		(await response.Content.ReadAsStringAsync()).ShouldBeEmpty();
		logs.MiddlewareEntries().ShouldHaveSingleItem().Message.ShouldBe("internal detail");
	}

	[Theory]
	[InlineData(typeof(LSCoreForbiddenException))]
	[InlineData(typeof(LSCoreUnauthenticatedException))]
	[InlineData(typeof(LSCoreBadRequestException))]
	[InlineData(typeof(LSCoreNotFoundException))]
	public async Task Invoke_mapped_exception_logs_nothing(Type exceptionType)
	{
		// The four mapped statuses are expected outcomes of a request, not faults, so they must not
		// produce log noise. Asserted at Trace so nothing is hidden by level filtering.
		var logs = new CapturingLoggerProvider();
		var exception = (Exception)Activator.CreateInstance(exceptionType, "expected")!;

		await using var pipeline = await ExceptionPipeline
			.Handling(logs, LogLevel.Trace)
			.Throwing(exception)
			.StartAsync();

		await pipeline.Client.GetAsync("/test");

		logs.MiddlewareEntries().ShouldBeEmpty();
	}

	[Fact]
	public async Task Invoke_message_containing_braces_is_logged_verbatim()
	{
		// The message is passed as the log message template, so a message carrying what looks like
		// a structured-logging placeholder could in principle break formatting. It does not: with
		// no arguments the template is emitted as written.
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs)
			.Throwing(new LSCoreInternalException("failed for {userId} and {0}"))
			.StartAsync();

		await pipeline.Client.GetAsync("/test");

		logs.MiddlewareEntries()
			.ShouldHaveSingleItem()
			.Message.ShouldBe("failed for {userId} and {0}");
	}

	[Fact]
	public async Task Invoke_logs_under_the_middleware_category()
	{
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs)
			.Throwing(new LSCoreInternalException("boom"))
			.StartAsync();

		await pipeline.Client.GetAsync("/test");

		logs.AtLeast(LogLevel.Error)
			.ShouldHaveSingleItem()
			.Category.ShouldBe(
				"LSCore.Exceptions.DependencyInjection.LSCoreExceptionsHandleMiddleware"
			);
	}
}
