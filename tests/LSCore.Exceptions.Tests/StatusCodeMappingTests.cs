using System.Net;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace LSCore.Exceptions.Tests;

public class StatusCodeMappingTests
{
	[Theory]
	[InlineData(typeof(LSCoreForbiddenException), 403)]
	[InlineData(typeof(LSCoreUnauthenticatedException), 401)]
	[InlineData(typeof(LSCoreBadRequestException), 400)]
	[InlineData(typeof(LSCoreNotFoundException), 404)]
	// LSCoreInternalException has no case of its own -- it shares the `default` arm. The name
	// invites the assumption that it is mapped like the other four, so pin that it is not.
	[InlineData(typeof(LSCoreInternalException), 500)]
	[InlineData(typeof(InvalidOperationException), 500)]
	public async Task Invoke_exception_thrown_downstream_maps_to_status_code(
		Type exceptionType,
		int expectedStatusCode
	)
	{
		var exception = (Exception)Activator.CreateInstance(exceptionType, "boom")!;

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(exception)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		((int)response.StatusCode).ShouldBe(expectedStatusCode);
	}

	[Theory]
	[InlineData(typeof(LSCoreForbiddenException))]
	[InlineData(typeof(LSCoreUnauthenticatedException))]
	[InlineData(typeof(LSCoreBadRequestException))]
	[InlineData(typeof(LSCoreNotFoundException))]
	public async Task Invoke_mapped_exception_writes_message_as_body(Type exceptionType)
	{
		var exception = (Exception)Activator.CreateInstance(exceptionType, "the message")!;

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(exception)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		(await response.Content.ReadAsStringAsync()).ShouldBe("the message");
	}

	[Theory]
	[InlineData(typeof(LSCoreInternalException))]
	[InlineData(typeof(InvalidOperationException))]
	public async Task Invoke_unmapped_exception_never_leaks_the_message(Type exceptionType)
	{
		// The information-disclosure boundary: the 500 arm sets the status code and stops, so the
		// message -- which may name a connection string, a table or a user -- only ever reaches the log.
		var exception = (Exception)
			Activator.CreateInstance(exceptionType, "connection string is Server=prod")!;

		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(exception)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(await response.Content.ReadAsStringAsync()).ShouldBeEmpty();
		response.Content.Headers.ContentType.ShouldBeNull();
	}

	[Fact]
	public async Task Invoke_no_exception_leaves_the_response_untouched()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Use(
				async (context, _) =>
				{
					context.Response.StatusCode = (int)HttpStatusCode.Created;
					context.Response.Headers["X-Downstream"] = "kept";
					context.Response.ContentType = "text/csv";
					await context.Response.WriteAsync("a,b");
				}
			)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.Created);
		response.Headers.GetValues("X-Downstream").ShouldBe(["kept"]);
		response.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
		(await response.Content.ReadAsStringAsync()).ShouldBe("a,b");
	}

	[Fact]
	public async Task Invoke_no_exception_reaches_the_mapped_endpoint()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.UseRouting()
			.MapGet("/ok")
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/ok");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync()).ShouldBe("ok");
	}

	[Fact]
	public async Task Invoke_mapped_exception_replaces_a_status_code_set_downstream()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Use(
				(HttpContext context, RequestDelegate _) =>
				{
					context.Response.StatusCode = (int)HttpStatusCode.Accepted;
					throw new LSCoreNotFoundException("gone");
				}
			)
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
		(await response.Content.ReadAsStringAsync()).ShouldBe("gone");
	}
}
