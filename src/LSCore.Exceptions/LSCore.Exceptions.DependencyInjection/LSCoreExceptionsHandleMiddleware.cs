using System.Net;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace LSCore.Exceptions.DependencyInjection;

public class LSCoreExceptionsHandleMiddleware(
	RequestDelegate next,
	ILogger<LSCoreExceptionsHandleMiddleware> logger
)
{
	private const string JsonContentType = "application/json; charset=utf-8";
	private const string PlainTextContentType = "text/plain; charset=utf-8";

	public async Task Invoke(HttpContext context)
	{
		try
		{
			await next(context);
		}
		catch (Exception ex)
		{
			await HandleExceptionAsync(context, ex);
		}
	}

	private async Task HandleExceptionAsync(HttpContext context, Exception exception)
	{
		// A client that goes away mid-request is a normal event, not an error. Nothing can be
		// written to a connection that is already gone, so only record it and stop.
		if (
			exception is OperationCanceledException
			&& context.RequestAborted.IsCancellationRequested
		)
		{
			logger.LogDebug(exception, "Request was aborted by the client.");
			return;
		}

		// Once the response is on the wire neither the status code nor the body can be changed;
		// setting them would throw and hide the real exception. Rethrow so the host aborts the
		// connection and the client sees a truncated response instead of a bogus success.
		if (context.Response.HasStarted)
		{
			logger.LogError(
				exception,
				"The response has already started, the exception handler will not be executed."
			);
			ExceptionDispatchInfo.Capture(exception).Throw();
		}

		// Task.WhenAll, .Result/.Wait() and reflection-based invocation all wrap the exception
		// that was actually thrown, which would otherwise be mapped as an unexpected error.
		exception = Unwrap(exception);

		switch (exception)
		{
			case LSCoreForbiddenException:
				await WriteResponseAsync(context, HttpStatusCode.Forbidden, exception.Message);
				break;

			case LSCoreUnauthenticatedException:
				await WriteResponseAsync(context, HttpStatusCode.Unauthorized, exception.Message);
				break;

			case LSCoreBadRequestException:
				await WriteResponseAsync(context, HttpStatusCode.BadRequest, exception.Message);
				break;

			case LSCoreNotFoundException:
				await WriteResponseAsync(context, HttpStatusCode.NotFound, exception.Message);
				break;

			// Handled exactly like an unexpected error, deliberately: the message may carry
			// internal detail, so it is logged and never returned to the caller.
			case LSCoreInternalException:
			default:
				logger.LogError(exception, exception.Message);
				context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
				break;
		}
	}

	/// <summary>
	/// Writes the exception message as the response body, declaring a content type so clients
	/// that dispatch on it can parse the payload. Validation errors arrive here as serialized
	/// JSON (see LSCore.Validation), everything else is plain text.
	/// </summary>
	private static async Task WriteResponseAsync(
		HttpContext context,
		HttpStatusCode statusCode,
		string message
	)
	{
		context.Response.StatusCode = (int)statusCode;

		if (string.IsNullOrEmpty(message))
			return;

		context.Response.ContentType = IsJson(message) ? JsonContentType : PlainTextContentType;
		await context.Response.WriteAsync(message);
	}

	private static bool IsJson(string message)
	{
		var trimmed = message.AsSpan().Trim();

		if (trimmed.Length < 2)
			return false;

		if ((trimmed[0] != '{' || trimmed[^1] != '}') && (trimmed[0] != '[' || trimmed[^1] != ']'))
			return false;

		try
		{
			using var _ = JsonDocument.Parse(message);
			return true;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	/// <summary>
	/// Peels off wrappers that carry a single meaningful exception, so the exception the caller
	/// actually threw decides the response. Aggregates holding more than one exception are left
	/// alone -- there is no single status code to map them to.
	/// </summary>
	private static Exception Unwrap(Exception exception)
	{
		while (true)
		{
			switch (exception)
			{
				case AggregateException { InnerExceptions.Count: 1 } aggregate:
					exception = aggregate.InnerExceptions[0];
					break;

				case TargetInvocationException { InnerException: { } inner }:
					exception = inner;
					break;

				default:
					return exception;
			}
		}
	}
}
