using System.Net;
using System.Reflection;
using LSCore.TestKit.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace LSCore.Exceptions.Tests;

public class FailureModeTests
{
	[Fact]
	public async Task Invoke_exception_after_the_response_started_is_rethrown_not_mapped()
	{
		// Once headers are on the wire the status code cannot be changed, so the middleware logs
		// and rethrows rather than throwing a second, misleading exception from the status setter.
		// The client keeps the 200 it was already told about and the body ends up truncated.
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs)
			.Use(
				async (context, _) =>
				{
					await context.Response.WriteAsync("partial");
					await context.Response.Body.FlushAsync();
					throw new LSCoreNotFoundException("too late");
				}
			)
			.StartAsync();

		var response = await pipeline.Client.GetAsync(
			"/test",
			HttpCompletionOption.ResponseHeadersRead
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		await Should.ThrowAsync<HttpRequestException>(() => response.Content.ReadAsStringAsync());

		var entry = logs.MiddlewareEntries().ShouldHaveSingleItem();
		entry.Level.ShouldBe(LogLevel.Error);
		entry.Message.ShouldBe(
			"The response has already started, the exception handler will not be executed."
		);
		entry.Exception.ShouldBeOfType<LSCoreNotFoundException>();
	}

	[Fact]
	public async Task Invoke_exception_from_an_intermediate_middleware_is_mapped()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Use(
				(HttpContext _, RequestDelegate _) => throw new LSCoreForbiddenException("blocked")
			)
			.UseRouting()
			.MapGet("/test")
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
		(await response.Content.ReadAsStringAsync()).ShouldBe("blocked");
	}

	[Fact]
	public async Task Invoke_client_disconnect_is_logged_at_debug_and_writes_nothing()
	{
		// A cancelled request is a normal event: the middleware records it at Debug and returns
		// without touching the response, because there is no longer a client to write to.
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs, LogLevel.Debug)
			.Use(
				(HttpContext context, RequestDelegate _) =>
				{
					context.RequestAborted = new CancellationToken(canceled: true);
					throw new OperationCanceledException("client went away");
				}
			)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		(await response.Content.ReadAsStringAsync()).ShouldBeEmpty();

		var entry = logs.MiddlewareEntries().ShouldHaveSingleItem();
		entry.Level.ShouldBe(LogLevel.Debug);
		entry.Message.ShouldBe("Request was aborted by the client.");
		logs.AtLeast(LogLevel.Warning).ShouldBeEmpty();
	}

	[Fact]
	public async Task Invoke_cancelled_task_exception_from_a_disconnect_takes_the_same_path()
	{
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs, LogLevel.Debug)
			.Use(
				(HttpContext context, RequestDelegate _) =>
				{
					context.RequestAborted = new CancellationToken(canceled: true);
					throw new TaskCanceledException("cancelled");
				}
			)
			.StartAsync();

		await pipeline.Client.GetAsync("/test");

		logs.MiddlewareEntries().ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Debug);
	}

	[Fact]
	public async Task Invoke_cancellation_without_a_disconnect_is_a_500()
	{
		// A cancellation the client did not ask for is a real fault -- a timeout, or a token wired
		// up wrongly -- so it keeps the loud path.
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs)
			.Throwing(new OperationCanceledException("timed out"))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		logs.MiddlewareEntries().ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Error);
	}

	[Fact]
	public async Task Invoke_aggregate_wrapping_one_exception_is_unwrapped()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new AggregateException(new LSCoreNotFoundException("wrapped")))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
		(await response.Content.ReadAsStringAsync()).ShouldBe("wrapped");
	}

	[Fact]
	public async Task Invoke_nested_aggregates_are_unwrapped_to_the_bottom()
	{
		var exception = new AggregateException(
			new AggregateException(new LSCoreBadRequestException("innermost"))
		);

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(exception)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Content.ReadAsStringAsync()).ShouldBe("innermost");
	}

	[Fact]
	public async Task Invoke_aggregate_with_several_exceptions_stays_a_500()
	{
		// There is no single status code for a fan-out failure, so an aggregate holding more than
		// one exception is deliberately left wrapped and treated as an unexpected error.
		var exception = new AggregateException(
			new LSCoreNotFoundException("first"),
			new LSCoreNotFoundException("second")
		);

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(exception)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(await response.Content.ReadAsStringAsync()).ShouldBeEmpty();
	}

	[Fact]
	public async Task Invoke_target_invocation_exception_is_unwrapped()
	{
		var exception = new TargetInvocationException(
			new LSCoreUnauthenticatedException("no token")
		);

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(exception)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		(await response.Content.ReadAsStringAsync()).ShouldBe("no token");
	}

	[Fact]
	public async Task Invoke_unwrapped_exception_is_what_gets_logged()
	{
		var inner = new InvalidOperationException("the real cause");
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await ExceptionPipeline
			.Handling(logs)
			.Throwing(new AggregateException(inner))
			.StartAsync();

		await pipeline.Client.GetAsync("/test");

		var entry = logs.MiddlewareEntries().ShouldHaveSingleItem();
		entry.Exception.ShouldBeSameAs(inner);
		entry.Message.ShouldBe("the real cause");
	}

	[Fact]
	public async Task Invoke_a_write_failure_inside_the_handler_propagates()
	{
		// Nothing catches a failure of the handler's own write, so it escapes the middleware and
		// tears down the request. Worth pinning: it means a broken response stream surfaces as the
		// I/O error rather than as the mapped status code.
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Use(
				(HttpContext context, RequestDelegate _) =>
				{
					context.Response.Body = new ThrowingStream();
					throw new LSCoreNotFoundException("never written");
				}
			)
			.StartAsync();

		var exception = await Should.ThrowAsync<IOException>(() =>
			pipeline.Client.GetAsync("/test")
		);

		exception.Message.ShouldBe("the response stream is broken");
	}

	private sealed class ThrowingStream : Stream
	{
		public override bool CanRead => false;
		public override bool CanSeek => false;
		public override bool CanWrite => true;
		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => 0;
			set { }
		}

		public override void Flush() => throw Broken();

		public override int Read(byte[] buffer, int offset, int count) =>
			throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) =>
			throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => throw Broken();

		public override Task WriteAsync(
			byte[] buffer,
			int offset,
			int count,
			CancellationToken cancellationToken
		) => throw Broken();

		public override ValueTask WriteAsync(
			ReadOnlyMemory<byte> buffer,
			CancellationToken cancellationToken = default
		) => throw Broken();

		private static IOException Broken() => new("the response stream is broken");
	}
}
