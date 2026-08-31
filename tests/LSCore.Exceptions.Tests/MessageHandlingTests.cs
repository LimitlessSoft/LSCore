using System.Net;
using Shouldly;
using Xunit;

namespace LSCore.Exceptions.Tests;

public class MessageHandlingTests
{
	[Fact]
	public async Task Invoke_parameterless_exception_returns_the_default_dotnet_message()
	{
		// Pinning a wart: an exception thrown with no message still produces a body, and that body
		// is the framework's "Exception of type ... was thrown." string -- a .NET type name handed
		// to an API caller. Callers relying on an empty body for a message-less exception will be
		// surprised.
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreNotFoundException())
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
		(await response.Content.ReadAsStringAsync()).ShouldBe(
			"Exception of type 'LSCore.Exceptions.LSCoreNotFoundException' was thrown."
		);
	}

	[Fact]
	public async Task Invoke_empty_message_returns_no_body_and_no_content_type()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreBadRequestException(string.Empty))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Content.ReadAsStringAsync()).ShouldBeEmpty();
		response.Content.Headers.ContentType.ShouldBeNull();
	}

	[Fact]
	public async Task Invoke_whitespace_message_is_written_as_a_body()
	{
		// The guard is IsNullOrEmpty, not IsNullOrWhiteSpace, so a blank-looking message still
		// produces a body and a content type.
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreBadRequestException("   "))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		(await response.Content.ReadAsStringAsync()).ShouldBe("   ");
		response.Content.Headers.ContentType!.MediaType.ShouldBe("text/plain");
	}

	[Fact]
	public async Task Invoke_plain_message_is_served_as_utf8_text()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreForbiddenException("not your resource"))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.Content.Headers.ContentType!.MediaType.ShouldBe("text/plain");
		response.Content.Headers.ContentType!.CharSet.ShouldBe("utf-8");
	}

	[Theory]
	[InlineData("{\"Name\":[\"Name is required\"]}")]
	[InlineData("[{\"field\":\"Age\"}]")]
	[InlineData("  {\"padded\":true}  ")]
	[InlineData("{}")]
	public async Task Invoke_json_message_is_served_as_json_and_verbatim(string message)
	{
		// This is the LSCore.Validation path: Validate() serializes its error dictionary into the
		// exception message, so the body has to survive byte for byte and arrive labelled as JSON.
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreBadRequestException(message))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.Content.Headers.ContentType!.MediaType.ShouldBe("application/json");
		(await response.Content.ReadAsStringAsync()).ShouldBe(message);
	}

	[Theory]
	[InlineData("{not json}")]
	[InlineData("{\"unterminated\": ")]
	[InlineData("{")]
	[InlineData("[1, 2")]
	[InlineData("plain {braces} inside")]
	public async Task Invoke_json_looking_but_invalid_message_falls_back_to_text(string message)
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreBadRequestException(message))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.Content.Headers.ContentType!.MediaType.ShouldBe("text/plain");
		(await response.Content.ReadAsStringAsync()).ShouldBe(message);
	}

	[Fact]
	public async Task Invoke_multiline_message_is_preserved_verbatim()
	{
		const string message = "line one\nline two\r\nline three\ttabbed";

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreBadRequestException(message))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		(await response.Content.ReadAsStringAsync()).ShouldBe(message);
	}

	[Fact]
	public async Task Invoke_unicode_message_round_trips()
	{
		const string message = "Грешка: корисник није пронађен — 日本語 🚀";

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreNotFoundException(message))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		(await response.Content.ReadAsStringAsync()).ShouldBe(message);
		response.Content.Headers.ContentType!.CharSet.ShouldBe("utf-8");
	}

	[Fact]
	public async Task Invoke_large_message_round_trips()
	{
		var message = new string('x', 512 * 1024);

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new LSCoreBadRequestException(message))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		(await response.Content.ReadAsStringAsync()).Length.ShouldBe(message.Length);
	}
}
