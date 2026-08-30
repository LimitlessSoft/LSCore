using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Web;
using CsCheck;
using LSCore.ApiClient.Rest;
using LSCore.TestKit.Http;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// Round-trip laws for the query string <c>GetAsJsonAsync</c> builds. The conversion itself is
/// private, so every property observes it the only way a caller can: through the URI the client
/// puts on the wire.
/// </summary>
public class QueryStringProperties
{
	/// <summary>
	/// Deliberately loaded with the characters that are structural in a URI -- the separators, the
	/// escape character, the fragment marker -- plus non-ASCII, since the encoder has to reach for
	/// UTF-8 there. Surrogate halves are left out: a generator that can emit a lone surrogate
	/// produces a string that is not encodable at all, which is a fact about the generator rather
	/// than about the code under test.
	/// </summary>
	private static readonly Gen<string> AnyValue = Gen.String[
		Gen.Char["abzAZ09 _-.~!*'();:@&=+$,/?#[]%\"<>\\|^{}`éümß日"],
		0,
		12
	];

	[Fact]
	public async Task Parsing_the_generated_query_string_reproduces_every_string_value()
	{
		await Gen.Select(AnyValue, AnyValue, AnyValue)
			.SampleAsync(
				async (first, second, third) =>
				{
					var parsed = await ParseAsync(
						new StringParameters
						{
							First = first,
							Second = second,
							Third = third,
						}
					);

					parsed[nameof(StringParameters.First)].ShouldBe(first);
					parsed[nameof(StringParameters.Second)].ShouldBe(second);
					parsed[nameof(StringParameters.Third)].ShouldBe(third);
					parsed.Count.ShouldBe(3);
				},
				iter: Iterations.Http
			);
	}

	/// <summary>
	/// The wire format of a value never depends on the culture of the host that produced it. The
	/// expected strings are built with <see cref="CultureInfo.InvariantCulture"/> explicitly, so
	/// this fails the moment a formatting call loses its culture argument -- which is exactly how
	/// a comma-separated decimal or a <c>dd.MM.yyyy</c> date reaches a consumer.
	/// </summary>
	[Fact]
	public async Task Formattable_values_are_written_culture_invariantly_and_parse_back()
	{
		await Gen.Select(Gen.DateTime, Gen.Decimal, Gen.Long, Gen.Guid)
			.SampleAsync(
				async (moment, amount, count, id) =>
				{
					var parsed = await ParseAsync(
						new FormattableParameters
						{
							Moment = moment,
							Amount = amount,
							Count = count,
							Id = id,
						}
					);

					parsed["Moment"].ShouldBe(moment.ToString("O", CultureInfo.InvariantCulture));
					parsed["Amount"].ShouldBe(amount.ToString(CultureInfo.InvariantCulture));
					parsed["Count"].ShouldBe(count.ToString(CultureInfo.InvariantCulture));
					parsed["Id"].ShouldBe(id.ToString());

					DateTime
						.ParseExact(
							parsed["Moment"]!,
							"O",
							CultureInfo.InvariantCulture,
							DateTimeStyles.RoundtripKind
						)
						.ShouldBe(moment);
					decimal.Parse(parsed["Amount"]!, CultureInfo.InvariantCulture).ShouldBe(amount);
				},
				iter: Iterations.Http
			);
	}

	/// <summary>
	/// A null property contributes nothing at all -- not an empty pair, not a stray separator --
	/// while an empty string is a value and is emitted as one. The two are easy to conflate and a
	/// consumer distinguishes them.
	/// </summary>
	[Fact]
	public async Task Null_properties_vanish_and_empty_strings_survive()
	{
		await Gen.Select(AnyValue.Null(), AnyValue.Null(), AnyValue.Null())
			.SampleAsync(
				async (first, second, third) =>
				{
					var parsed = await ParseAsync(
						new StringParameters
						{
							First = first,
							Second = second,
							Third = third,
						}
					);

					string?[] values = [first, second, third];
					parsed.Count.ShouldBe(values.Count(x => x is not null));

					foreach (var (name, value) in new[] { "First", "Second", "Third" }.Zip(values))
						parsed[name].ShouldBe(value);
				},
				iter: Iterations.Http
			);
	}

	/// <summary>
	/// However the parameters come out, the result is a well-formed query: the separators alternate
	/// with pairs, so no <c>?&amp;</c>, no <c>&amp;&amp;</c> and nothing dangling at the end. This
	/// is the shape that broke when a request URI already ended in a bare <c>?</c>.
	/// </summary>
	[Fact]
	public async Task The_generated_query_is_always_well_formed_however_it_is_appended()
	{
		await Gen.Select(
				AnyValue,
				AnyValue.Null(),
				Gen.OneOfConst("/items", "/items?", "/items&", "/items?page=1")
			)
			.SampleAsync(
				async (first, second, requestUri) =>
				{
					var uri = await PathAndQueryAsync(
						new StringParameters { First = first, Second = second },
						requestUri
					);

					uri.ShouldNotContain("?&");
					uri.ShouldNotContain("&&");
					uri.ShouldNotEndWith("&");
					uri.Count(c => c == '?').ShouldBeLessThanOrEqualTo(1);
				},
				iter: Iterations.Http
			);
	}

	private static async Task<NameValueCollection> ParseAsync(object parameters) =>
		HttpUtility.ParseQueryString(
			new Uri(BaseAddress + await PathAndQueryAsync(parameters)).Query
		);

	/// <summary>
	/// Drives the extension through a recording handler and hands back what the client actually
	/// requested. <c>LSCore.ApiClient.Rest.Tests</c> has an equivalent probe, but it is internal to
	/// that assembly.
	/// </summary>
	private static async Task<string> PathAndQueryAsync(
		object parameters,
		string requestUri = "/items"
	)
	{
		var handler = RecordingHttpMessageHandler.RespondingWith(HttpStatusCode.OK);
		using var client = new HttpClient(handler) { BaseAddress = new Uri(BaseAddress) };

		await client.GetAsJsonAsync(requestUri, parameters);

		return handler.LastRequest.RequestUri!.PathAndQuery.TrimStart('/');
	}

	private const string BaseAddress = "https://api.test/";

	private sealed class StringParameters
	{
		public string? First { get; set; }
		public string? Second { get; set; }
		public string? Third { get; set; }
	}

	private sealed class FormattableParameters
	{
		public DateTime Moment { get; set; }
		public decimal Amount { get; set; }
		public long Count { get; set; }
		public Guid Id { get; set; }
	}
}
