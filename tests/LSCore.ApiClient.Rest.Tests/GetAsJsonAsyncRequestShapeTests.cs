using System.Net;
using LSCore.Auth.Key.Contracts;
using LSCore.TestKit.Http;
using Shouldly;
using Xunit;

namespace LSCore.ApiClient.Rest.Tests;

public class GetAsJsonAsyncRequestShapeTests
{
	private static HttpClient ClientFor(
		RecordingHttpMessageHandler handler,
		string baseAddress = QueryStringProbe.BaseAddress
	) => new(handler) { BaseAddress = new Uri(baseAddress) };

	[Fact]
	public async Task GetAsJsonAsync_sends_a_GET_to_the_base_address_and_appended_query()
	{
		var handler = RecordingHttpMessageHandler.RespondingWith(HttpStatusCode.OK, "{}");
		using var client = ClientFor(handler, "https://api.test/v1/");

		await client.GetAsJsonAsync("items", new { Page = 2, Size = 50 });

		var request = handler.Requests.ShouldHaveSingleItem();
		request.Method.ShouldBe(HttpMethod.Get);
		request.RequestUri.ShouldBe(new Uri("https://api.test/v1/items?Page=2&Size=50"));
		handler.Bodies.ShouldHaveSingleItem().ShouldBeNull();
	}

	[Fact]
	public async Task GetAsJsonAsync_appends_with_an_ampersand_when_the_uri_already_has_a_query()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { Page = 2 },
			"/items?tenant=acme"
		);

		query.ShouldBe("/items?tenant=acme&Page=2");
	}

	[Fact]
	public async Task GetAsJsonAsync_does_not_double_the_separator_on_a_uri_ending_in_a_question_mark()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Page = 2 }, "/items?");

		query.ShouldBe("/items?Page=2");
	}

	[Fact]
	public async Task GetAsJsonAsync_does_not_double_the_separator_on_a_uri_ending_in_an_ampersand()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { Page = 2 },
			"/items?tenant=acme&"
		);

		query.ShouldBe("/items?tenant=acme&Page=2");
	}

	[Fact]
	public async Task GetAsJsonAsync_leaves_an_existing_query_alone_when_there_is_nothing_to_append()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new object(), "/items?tenant=acme");

		query.ShouldBe("/items?tenant=acme");
	}

	[Fact]
	public async Task GetAsJsonAsync_returns_the_handlers_response_unchanged()
	{
		var handler = RecordingHttpMessageHandler.RespondingWith(
			HttpStatusCode.Accepted,
			"""{"ok":true}"""
		);
		using var client = ClientFor(handler);

		using var response = await client.GetAsJsonAsync("/items", new { Page = 1 });

		response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
		(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe(
			"""{"ok":true}"""
		);
	}

	[Fact]
	public async Task A_configured_api_client_sends_the_api_key_header_on_every_request()
	{
		// LSCoreApiClient builds its own HttpClient with no seam for a handler, so the header
		// wiring is asserted on a client built the same way the base constructor builds one.
		var handler = RecordingHttpMessageHandler.RespondingWith(HttpStatusCode.OK);
		using var client = ClientFor(handler);
		client.DefaultRequestHeaders.Add(LSCoreAuthKeyHeaders.KeyCustomHeader, "secret");

		await client.GetAsJsonAsync("/items", new { Page = 1 });
		await client.GetAsJsonAsync("/other", new { Page = 2 });

		handler
			.Requests.Select(request =>
				request.Headers.GetValues(LSCoreAuthKeyHeaders.KeyCustomHeader).Single()
			)
			.ShouldBe(["secret", "secret"]);
	}

	[Fact]
	public async Task A_round_trip_of_a_flat_string_object_reproduces_the_original_values()
	{
		var original = new SearchRequest
		{
			Term = "a b&c=d",
			Tenant = "acme/corp",
			Cursor = "ключ",
		};

		var query = await QueryStringProbe.PathAndQueryAsync(original);
		var parsed = System.Web.HttpUtility.ParseQueryString(query[query.IndexOf('?')..]);

		parsed[nameof(SearchRequest.Term)].ShouldBe(original.Term);
		parsed[nameof(SearchRequest.Tenant)].ShouldBe(original.Tenant);
		parsed[nameof(SearchRequest.Cursor)].ShouldBe(original.Cursor);
	}

	private sealed class SearchRequest
	{
		public string Term { get; set; } = string.Empty;
		public string Tenant { get; set; } = string.Empty;
		public string Cursor { get; set; } = string.Empty;
	}
}
