using System.Net;
using System.Text.Json;
using LSCore.DependencyInjection;
using LSCore.TestKit.GlobalState;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// <c>src/SampleApps/Validation/Sample.Validation.Api</c>. Validation resolves its validator
/// through <c>Container.ServiceProvider</c>, which is process-global, so this class joins the
/// non-parallel global-state collection and re-points the container at its own app before every
/// test.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class SampleAppValidationTests : IClassFixture<ValidationSampleApp>
{
	private readonly HttpClient _client;

	public SampleAppValidationTests(ValidationSampleApp app)
	{
		_client = app.CreateClient();
		Container.ServiceProvider = app.RootProvider();
	}

	[Fact]
	public async Task Valid_body_is_accepted()
	{
		var response = await _client.PostJson(
			"/register",
			new { Username = "validuser", Password = "passw0rd" }
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Body()).ShouldBe("User succesfully registered!");
	}

	[Fact]
	public async Task Invalid_body_is_a_400_carrying_the_FluentValidation_failures_as_json()
	{
		var response = await _client.PostJson("/register", new { Username = "ab", Password = "x" });

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

		var failures = await response.Json();
		failures.ValueKind.ShouldBe(JsonValueKind.Array);
		failures
			.EnumerateArray()
			.Select(x => x.GetProperty("PropertyName").GetString())
			.ShouldContain("Username");
	}

	[Fact]
	public async Task Validation_message_attribute_reaches_the_response()
	{
		var response = await _client.PostJson(
			"/register",
			new { Username = "validuser", Password = "!!!!!!!!!" }
		);

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Body()).ShouldContain("Password must contain only letters and numbers.");
	}

	[Fact]
	public async Task Unguarded_endpoint_is_untouched_by_validation()
	{
		var response = await _client.Get("/users");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}
}

/// <summary>
/// <c>src/SampleApps/Sample.ValidationWithRepository.Api</c>, where a validation rule reaches into
/// a repository. Its store is a static list, so each test registers a name of its own.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class SampleAppValidationWithRepositoryTests
	: IClassFixture<ValidationWithRepositorySampleApp>
{
	private readonly HttpClient _client;

	public SampleAppValidationWithRepositoryTests(ValidationWithRepositorySampleApp app)
	{
		_client = app.CreateClient();
		Container.ServiceProvider = app.RootProvider();
	}

	private Task<HttpResponseMessage> Register(string username) =>
		_client.PostJson("/register", new { Username = username, Password = "passw0rd" });

	[Fact]
	public async Task First_registration_of_a_username_is_accepted()
	{
		var response = await Register("first-arrival");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
	}

	[Fact]
	public async Task Second_registration_of_a_username_fails_the_repository_backed_rule()
	{
		(await Register("repeat-arrival")).StatusCode.ShouldBe(HttpStatusCode.OK);

		var response = await Register("repeat-arrival");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Body()).ShouldContain("User with given username already exists");
	}
}

/// <summary>
/// <c>src/SampleApps/Mapper/Sample.Mapper.Api</c>: mapping resolved through the process-global
/// container, and a repository miss travelling out as a 404.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class SampleAppMapperTests : IClassFixture<MapperSampleApp>
{
	private readonly HttpClient _client;

	public SampleAppMapperTests(MapperSampleApp app)
	{
		_client = app.CreateClient();
		Container.ServiceProvider = app.RootProvider();
	}

	[Fact]
	public async Task Collection_endpoint_returns_the_mapped_dto_and_nothing_else()
	{
		var response = await _client.Get("/products");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);

		var products = await response.Json();
		products.ValueKind.ShouldBe(JsonValueKind.Array);
		products.GetArrayLength().ShouldBe(3);
		foreach (var product in products.EnumerateArray())
			product
				.EnumerateObject()
				.Select(x => x.Name)
				.ShouldBe(["id", "name"], ignoreOrder: true);
	}

	[Fact]
	public async Task Single_endpoint_maps_the_requested_entity()
	{
		var response = await _client.Get("/products/1");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Json()).GetProperty("name").GetString().ShouldBe("Product 1");
	}

	[Fact]
	public async Task Missing_entity_becomes_a_404_through_the_exceptions_middleware()
	{
		var response = await _client.Get("/products/999");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
	}
}

/// <summary>
/// <c>src/SampleApps/SortAndPage/Sample.SortAndPage.Api</c>. The sample seeds its products
/// randomly, so the assertions here are about ordering and page arithmetic rather than about any
/// particular row.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public class SampleAppSortAndPageTests : IClassFixture<SortAndPageSampleApp>
{
	private readonly HttpClient _client;

	public SampleAppSortAndPageTests(SortAndPageSampleApp app)
	{
		_client = app.CreateClient();
		Container.ServiceProvider = app.RootProvider();
	}

	private static (JsonElement Payload, JsonElement Pagination) Split(JsonElement response) =>
		(response.GetProperty("payload"), response.GetProperty("pagination"));

	[Fact]
	public async Task Page_is_no_larger_than_the_requested_size_and_the_totals_agree()
	{
		var response = await _client.Get("/products?pageSize=5&currentPage=1");

		response.StatusCode.ShouldBe(HttpStatusCode.OK);

		var (payload, pagination) = Split(await response.Json());
		var totalCount = pagination.GetProperty("totalCount").GetInt32();

		pagination.GetProperty("page").GetInt32().ShouldBe(1);
		pagination.GetProperty("pageSize").GetInt32().ShouldBe(5);
		pagination
			.GetProperty("totalPages")
			.GetInt32()
			.ShouldBe((int)Math.Ceiling(totalCount / 5.0));
		payload.GetArrayLength().ShouldBeLessThanOrEqualTo(5);
	}

	[Fact]
	public async Task Consecutive_pages_do_not_overlap()
	{
		var first = Split(await (await _client.Get("/products?sortColumn=Id&pageSize=5")).Json());
		var second = Split(
			await (await _client.Get("/products?sortColumn=Id&pageSize=5&currentPage=2")).Json()
		);

		var firstIds = first.Payload.EnumerateArray().Select(x => x.GetProperty("id").GetInt64());
		var secondIds = second.Payload.EnumerateArray().Select(x => x.GetProperty("id").GetInt64());

		firstIds.Intersect(secondIds).ShouldBeEmpty();
	}

	[Fact]
	public async Task Sorting_by_name_honours_the_direction()
	{
		var ascending = await Names(
			"/products?sortColumn=Name&sortDirection=Ascending&pageSize=20"
		);
		var descending = await Names(
			"/products?sortColumn=Name&sortDirection=Descending&pageSize=20"
		);

		ascending.ShouldBe([.. ascending.OrderBy(x => x)]);
		descending.ShouldBe([.. descending.OrderByDescending(x => x)]);
		return;

		async Task<List<string>> Names(string url)
		{
			var response = await _client.Get(url);
			response.StatusCode.ShouldBe(HttpStatusCode.OK);
			return
			[
				.. Split(await response.Json())
					.Payload.EnumerateArray()
					.Select(x => x.GetProperty("name").GetString()!),
			];
		}
	}

	[Fact]
	public async Task Page_size_of_zero_is_rejected_as_a_bad_request()
	{
		// Regression guard: a page size of zero used to reach the pagination arithmetic and
		// divide by zero, which surfaced as a 500.
		var response = await _client.Get("/products?pageSize=0");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Body()).ShouldContain("PageSize must be at least 1");
	}

	[Fact]
	public async Task Current_page_of_zero_is_rejected_as_a_bad_request()
	{
		var response = await _client.Get("/products?currentPage=0");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Body()).ShouldContain("CurrentPage must be at least 1");
	}

	[Fact]
	public async Task Page_size_above_the_maximum_is_rejected_as_a_bad_request()
	{
		var response = await _client.Get("/products?pageSize=1001");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		(await response.Body()).ShouldContain("PageSize must be at most 1000");
	}
}
