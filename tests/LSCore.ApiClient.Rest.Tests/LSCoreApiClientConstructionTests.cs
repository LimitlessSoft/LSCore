using LSCore.Auth.Key.Contracts;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.ApiClient.Rest.Tests;

public class LSCoreApiClientConstructionTests
{
	private static ILSCoreApiClientRestConfiguration Configuration(
		string? baseUrl = "https://api.test/",
		string? apiKey = null
	)
	{
		var configuration = Substitute.For<ILSCoreApiClientRestConfiguration>();
		configuration.BaseUrl.Returns(baseUrl!);
		configuration.LSCoreApiKey.Returns(apiKey);
		return configuration;
	}

	[Fact]
	public void Constructor_sets_the_base_address_from_the_configured_base_url()
	{
		var client = new TestApiClient(Configuration("https://api.test/v1/"));

		client.HttpClient.BaseAddress.ShouldBe(new Uri("https://api.test/v1/"));
	}

	[Fact]
	public void Constructor_adds_the_api_key_header_when_a_key_is_configured()
	{
		var client = new TestApiClient(Configuration(apiKey: "secret"));

		client
			.HttpClient.DefaultRequestHeaders.GetValues(LSCoreAuthKeyHeaders.KeyCustomHeader)
			.ShouldBe(["secret"]);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void Constructor_omits_the_api_key_header_when_the_key_is_blank(string? apiKey)
	{
		var client = new TestApiClient(Configuration(apiKey: apiKey));

		client
			.HttpClient.DefaultRequestHeaders.Contains(LSCoreAuthKeyHeaders.KeyCustomHeader)
			.ShouldBeFalse();
	}

	[Fact]
	public void Constructor_with_a_null_base_url_throws_ArgumentNullException()
	{
		// BaseUrl is a non-nullable string with no `required` modifier, so a configuration
		// created without one reaches `new Uri(null)` and fails with the Uri constructor's own
		// parameter name rather than anything the caller can act on.
		var exception = Should.Throw<ArgumentNullException>(() =>
			new TestApiClient(Configuration(baseUrl: null))
		);

		exception.ParamName.ShouldBe("uriString");
	}

	[Fact]
	public void Constructor_with_a_malformed_base_url_throws_UriFormatException() =>
		Should.Throw<UriFormatException>(() => new TestApiClient(Configuration("not a url")));

	[Fact]
	public void Constructor_with_an_empty_base_url_throws_UriFormatException() =>
		Should.Throw<UriFormatException>(() => new TestApiClient(Configuration("")));

	[Fact]
	public void BaseAddress_without_a_trailing_slash_drops_its_last_path_segment()
	{
		// Standard HttpClient behaviour, but it bites hard here: a BaseUrl of
		// "https://api.test/v1" silently resolves "items" against "https://api.test/", losing
		// the "/v1" prefix on every relative request. Pinned so the trailing slash stays a
		// documented requirement of BaseUrl.
		var client = new TestApiClient(Configuration("https://api.test/v1"));

		new Uri(client.HttpClient.BaseAddress!, "items").ShouldBe(
			new Uri("https://api.test/items")
		);

		var withSlash = new TestApiClient(Configuration("https://api.test/v1/"));

		new Uri(withSlash.HttpClient.BaseAddress!, "items").ShouldBe(
			new Uri("https://api.test/v1/items")
		);
	}

	[Fact]
	public void Every_instance_constructs_its_own_HttpClient()
	{
		// LSCoreApiClient does `protected readonly HttpClient _httpClient = new();` and the DI
		// extension registers clients as transient, so every resolution allocates a socket-owning
		// HttpClient that nothing ever disposes. Pinned as the current behaviour; the fix is
		// IHttpClientFactory.
		var configuration = Configuration();

		var clients = Enumerable.Range(0, 3).Select(_ => new TestApiClient(configuration)).ToList();

		clients.Select(client => client.HttpClient).Distinct().Count().ShouldBe(3);
	}

	[Fact]
	public void Constructor_reads_the_configuration_only_at_construction_time()
	{
		// The base address is snapshotted into the HttpClient, so mutating the singleton
		// configuration afterwards has no effect on clients already resolved.
		var configuration = new LSCoreApiClientRestConfiguration<TestApiClient>
		{
			BaseUrl = "https://original.test/",
		};
		var client = new TestApiClient(configuration);

		configuration.BaseUrl = "https://changed.test/";

		client.HttpClient.BaseAddress.ShouldBe(new Uri("https://original.test/"));
	}
}
