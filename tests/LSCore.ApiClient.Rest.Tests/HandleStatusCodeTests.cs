using System.Net;
using LSCore.Exceptions;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.ApiClient.Rest.Tests;

public class HandleStatusCodeTests
{
	private static TestApiClient Client()
	{
		var configuration = Substitute.For<ILSCoreApiClientRestConfiguration>();
		configuration.BaseUrl.Returns("https://api.test/");
		return new TestApiClient(configuration);
	}

	[Fact]
	public void HandleStatusCode_with_a_null_response_throws_LSCoreBadRequestException()
	{
		var exception = Should.Throw<LSCoreBadRequestException>(() => Client().Handle(null));

		exception.Message.ShouldBe("Response is null.");
	}

	[Theory]
	[InlineData(200)]
	[InlineData(201)]
	[InlineData(202)]
	[InlineData(204)]
	[InlineData(206)]
	[InlineData(299)]
	public void HandleStatusCode_returns_for_any_success_status_code(int statusCode)
	{
		using var response = new HttpResponseMessage((HttpStatusCode)statusCode);

		Should.NotThrow(() => Client().Handle(response));
	}

	[Theory]
	[InlineData(400, typeof(LSCoreBadRequestException))]
	[InlineData(401, typeof(LSCoreUnauthenticatedException))]
	[InlineData(403, typeof(LSCoreForbiddenException))]
	[InlineData(404, typeof(LSCoreNotFoundException))]
	[InlineData(301, typeof(LSCoreInternalException))]
	[InlineData(302, typeof(LSCoreInternalException))]
	[InlineData(304, typeof(LSCoreInternalException))]
	[InlineData(405, typeof(LSCoreInternalException))]
	[InlineData(409, typeof(LSCoreInternalException))]
	[InlineData(422, typeof(LSCoreInternalException))]
	[InlineData(429, typeof(LSCoreInternalException))]
	[InlineData(500, typeof(LSCoreInternalException))]
	[InlineData(502, typeof(LSCoreInternalException))]
	[InlineData(503, typeof(LSCoreInternalException))]
	public void HandleStatusCode_maps_each_failure_status_code_to_its_exception(
		int statusCode,
		Type expected
	)
	{
		using var response = new HttpResponseMessage((HttpStatusCode)statusCode);

		Should.Throw(() => Client().Handle(response), expected);
	}

	[Fact]
	public void HandleStatusCode_with_400_carries_the_bad_request_message()
	{
		using var response = new HttpResponseMessage(HttpStatusCode.BadRequest);

		Should
			.Throw<LSCoreBadRequestException>(() => Client().Handle(response))
			.Message.ShouldBe("Microservice API returned bad request.");
	}

	[Theory]
	[InlineData(429)]
	[InlineData(500)]
	[InlineData(503)]
	public void HandleStatusCode_reports_the_offending_status_code_in_the_message(int statusCode)
	{
		using var response = new HttpResponseMessage((HttpStatusCode)statusCode);

		Should
			.Throw<LSCoreInternalException>(() => Client().Handle(response))
			.Message.ShouldBe($"Microservice API returned unhandled status code {statusCode}.");
	}

	[Theory]
	[InlineData(401)]
	[InlineData(403)]
	[InlineData(404)]
	public void HandleStatusCode_throws_the_parameterless_exception_for_auth_and_not_found(
		int statusCode
	)
	{
		// These three are thrown without a message, so callers see the default .NET
		// "Exception of type '...' was thrown." text rather than anything about the API.
		using var response = new HttpResponseMessage((HttpStatusCode)statusCode);

		var exception = Should.Throw<Exception>(() => Client().Handle(response));

		exception.Message.ShouldBe($"Exception of type '{exception.GetType()}' was thrown.");
	}

	[Fact]
	public void HandleStatusCode_ignores_the_response_body_when_deciding()
	{
		using var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
		{
			Content = new StringContent("""{"error":"details the caller never sees"}"""),
		};

		Should
			.Throw<LSCoreBadRequestException>(() => Client().Handle(response))
			.Message.ShouldBe("Microservice API returned bad request.");
	}
}
