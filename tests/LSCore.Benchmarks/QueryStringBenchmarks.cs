using System.Net;
using BenchmarkDotNet.Attributes;
using LSCore.ApiClient.Rest;

namespace LSCore.Benchmarks;

/// <summary>
/// The query string builder reflects over the parameter object on every request: one
/// <c>GetProperties()</c> call, then a <c>GetValue</c> per property, followed by
/// <c>HttpUtility.UrlEncode</c> for the name and for the value. Nothing is cached between calls,
/// so this is paid per outgoing request.
/// </summary>
[MemoryDiagnoser]
public class QueryStringBenchmarks
{
	private readonly HttpClient _client = new(new NoOpHandler())
	{
		BaseAddress = new Uri("https://api.test/"),
	};

	private readonly SmallParameters _small = new()
	{
		Page = 1,
		PageSize = 25,
		Search = "widget",
	};

	private readonly WideParameters _wide = new()
	{
		First = "a",
		Second = "b",
		Third = "c",
		Fourth = 4,
		Fifth = 5,
		Sixth = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		Seventh = Guid.Empty,
		Eighth = true,
		Ninth = [1, 2, 3, 4, 5],
		Tenth = "j",
	};

	[Benchmark(Baseline = true)]
	public Task<HttpResponseMessage> ThreeProperties() => _client.GetAsJsonAsync("/items", _small);

	[Benchmark]
	public Task<HttpResponseMessage> TenPropertiesOneOfThemACollection() =>
		_client.GetAsJsonAsync("/items", _wide);

	public sealed class SmallParameters
	{
		public int Page { get; set; }
		public int PageSize { get; set; }
		public string? Search { get; set; }
	}

	public sealed class WideParameters
	{
		public string? First { get; set; }
		public string? Second { get; set; }
		public string? Third { get; set; }
		public int Fourth { get; set; }
		public long Fifth { get; set; }
		public DateTime Sixth { get; set; }
		public Guid Seventh { get; set; }
		public bool Eighth { get; set; }
		public int[]? Ninth { get; set; }
		public string? Tenth { get; set; }
	}

	/// <summary>Answers without a network, so what is measured is the URI construction.</summary>
	private sealed class NoOpHandler : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(
			HttpRequestMessage request,
			CancellationToken cancellationToken
		) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
	}
}
