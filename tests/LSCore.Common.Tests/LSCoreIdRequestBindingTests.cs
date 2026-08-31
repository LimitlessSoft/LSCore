using System.Net;
using System.Text;
using LSCore.Common.Contracts;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.Common.Tests;

/// <summary>
/// LSCoreIdRequest exists to be bound by ASP.NET Core, so these go through a real MVC pipeline
/// rather than calling a model binder directly.
/// </summary>
public class LSCoreIdRequestBindingTests
{
	private static Task<TestPipeline> StartAsync() =>
		new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
				services
					.AddControllers()
					.AddApplicationPart(typeof(IdRequestBindingController).Assembly)
			)
			.UseRouting()
			.Use(app => app.MapControllers())
			.StartAsync();

	[Theory]
	[InlineData("?id=42", 42L)]
	[InlineData("?Id=42", 42L)]
	[InlineData("?id=-7", -7L)]
	[InlineData("?id=9223372036854775807", long.MaxValue)]
	[InlineData("?id=-9223372036854775808", long.MinValue)]
	public async Task Binds_from_a_query_string(string query, long expected)
	{
		await using var pipeline = await StartAsync();

		var body = await pipeline.Client.GetStringAsync($"/id-request{query}");

		body.ShouldBe(expected.ToString());
	}

	[Fact]
	public async Task Binds_from_an_empty_query_string_to_zero()
	{
		// Complex-type binding still constructs the model when nothing matches, so a missing id
		// arrives as 0 rather than as a 400.
		await using var pipeline = await StartAsync();

		var body = await pipeline.Client.GetStringAsync("/id-request");

		body.ShouldBe("0");
	}

	[Fact]
	public async Task Query_string_id_that_is_not_a_number_is_rejected_with_400()
	{
		await using var pipeline = await StartAsync();

		var response = await pipeline.Client.GetAsync("/id-request?id=abc");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
	}

	[Theory]
	[InlineData("""{"id":42}""", 42L)]
	[InlineData("""{"Id":-7}""", -7L)]
	[InlineData("""{"id":9223372036854775807}""", long.MaxValue)]
	[InlineData("{}", 0L)]
	public async Task Binds_from_a_JSON_body(string json, long expected)
	{
		await using var pipeline = await StartAsync();

		var response = await pipeline.Client.PostAsync(
			"/id-request",
			new StringContent(json, Encoding.UTF8, "application/json")
		);

		response.EnsureSuccessStatusCode();
		(await response.Content.ReadAsStringAsync()).ShouldBe(expected.ToString());
	}
}

// Top level on purpose: MVC's controller discovery checks TypeInfo.IsPublic, which is false for a
// nested type, so a controller declared inside the test class is silently never routed.
[ApiController]
[Route("id-request")]
public class IdRequestBindingController : ControllerBase
{
	[HttpGet]
	public long Query([FromQuery] LSCoreIdRequest request) => request.Id;

	[HttpPost]
	public long Body([FromBody] LSCoreIdRequest request) => request.Id;
}
