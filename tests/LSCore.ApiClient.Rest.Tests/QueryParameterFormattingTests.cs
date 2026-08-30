using System.Globalization;
using System.Reflection;
using Shouldly;
using Xunit;

namespace LSCore.ApiClient.Rest.Tests;

public class QueryParameterFormattingTests
{
	[Fact]
	public async Task Scalars_are_emitted_as_name_value_pairs_in_declaration_order()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Name = "value", Page = 2 });

		query.ShouldBe("/items?Name=value&Page=2");
	}

	[Fact]
	public async Task Values_are_url_encoded()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Name = "a b&c" });

		query.ShouldBe("/items?Name=a+b%26c");
	}

	[Fact]
	public async Task Null_valued_properties_are_omitted()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { Name = (string?)null, Page = 2 }
		);

		query.ShouldBe("/items?Page=2");
	}

	[Fact]
	public async Task An_object_with_no_properties_leaves_the_request_uri_untouched()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new object());

		query.ShouldBe("/items");
	}

	[Fact]
	public async Task An_object_whose_properties_are_all_null_leaves_the_request_uri_untouched()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { First = (string?)null, Second = (int?)null }
		);

		query.ShouldBe("/items");
	}

	[Fact]
	public async Task A_collection_expands_to_a_repeated_key()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Id = new[] { 1, 2, 3 } });

		query.ShouldBe("/items?Id=1&Id=2&Id=3");
	}

	[Fact]
	public async Task A_string_is_treated_as_a_scalar_and_not_enumerated_per_character()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Name = "abc" });

		query.ShouldBe("/items?Name=abc");
	}

	[Fact]
	public async Task Null_elements_inside_a_collection_are_skipped()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { Id = new string?[] { "a", null, "b" } }
		);

		query.ShouldBe("/items?Id=a&Id=b");
	}

	[Fact]
	public async Task An_empty_collection_contributes_nothing_and_leaves_no_stray_separator()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { Id = Array.Empty<int>(), Name = "x" }
		);

		query.ShouldBe("/items?Name=x");
	}

	[Fact]
	public async Task A_nested_complex_object_is_rejected_rather_than_serialised_to_its_type_name()
	{
		var exception = await Should.ThrowAsync<ArgumentException>(() =>
			QueryStringProbe.PathAndQueryAsync(new { Inner = new IdHolder() })
		);

		exception.ParamName.ShouldBe("Inner");
		exception.Message.ShouldContain("cannot be converted to a query parameter");
	}

	[Fact]
	public async Task A_collection_of_complex_objects_is_rejected_too()
	{
		var exception = await Should.ThrowAsync<ArgumentException>(() =>
			QueryStringProbe.PathAndQueryAsync(new { Inner = new[] { new IdHolder() } })
		);

		exception.ParamName.ShouldBe("Inner");
	}

	[Fact]
	public async Task Booleans_are_emitted_lowercase()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Flag = true, Other = false });

		query.ShouldBe("/items?Flag=true&Other=false");
	}

	[Fact]
	public async Task An_enum_is_emitted_as_its_name()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Day = DayOfWeek.Tuesday });

		query.ShouldBe("/items?Day=Tuesday");
	}

	[Fact]
	public async Task A_guid_is_emitted_in_its_canonical_dashed_form()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { Id = Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff") }
		);

		query.ShouldBe("/items?Id=6f9619ff-8b86-d011-b42d-00cf4fc964ff");
	}

	[Fact]
	public async Task Date_and_time_values_are_emitted_in_round_trippable_iso_8601()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new
			{
				When = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc),
				Offset = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.FromHours(2)),
				Day = new DateOnly(2026, 3, 4),
				Time = new TimeOnly(5, 6, 7),
				Duration = TimeSpan.FromMinutes(90),
			}
		);

		query.ShouldBe(
			"/items?When=2026-03-04T05%3a06%3a07.0000000Z"
				+ "&Offset=2026-03-04T05%3a06%3a07.0000000%2b02%3a00"
				+ "&Day=2026-03-04"
				+ "&Time=05%3a06%3a07.0000000"
				+ "&Duration=01%3a30%3a00"
		);
	}

	[Fact]
	public async Task A_uri_is_emitted_as_its_string_form()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(
			new { Callback = new Uri("https://x.test/a") }
		);

		query.ShouldBe("/items?Callback=https%3a%2f%2fx.test%2fa");
	}

	[Fact]
	public async Task A_char_is_emitted_as_a_single_character()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new { Grade = 'q' });

		query.ShouldBe("/items?Grade=q");
	}

	[Fact]
	public async Task A_nullable_value_type_is_emitted_when_it_has_a_value_and_omitted_when_not()
	{
		(await QueryStringProbe.PathAndQueryAsync(new { Page = (int?)5 })).ShouldBe(
			"/items?Page=5"
		);
		(await QueryStringProbe.PathAndQueryAsync(new { Page = (int?)null })).ShouldBe("/items");
	}

	[Theory]
	[InlineData("de-DE")]
	[InlineData("en-US")]
	[InlineData("")]
	public async Task Values_are_formatted_invariantly_whatever_the_current_culture_is(
		string culture
	)
	{
		// de-DE writes a comma decimal separator and dd.MM.yyyy dates, so a culture-sensitive
		// formatter would emit "1,5" here and produce a query string that changes meaning with
		// the locale of the host. The empty case is the invariant culture.
		var previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture =
				culture.Length == 0 ? CultureInfo.InvariantCulture : new CultureInfo(culture);

			var query = await QueryStringProbe.PathAndQueryAsync(
				new
				{
					Amount = 1.5m,
					Ratio = 2.25d,
					When = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Unspecified),
				}
			);

			query.ShouldBe("/items?Amount=1.5&Ratio=2.25&When=2026-03-04T05%3a06%3a07.0000000");
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	[Fact]
	public async Task Inherited_properties_are_included()
	{
		var query = await QueryStringProbe.PathAndQueryAsync(new DerivedHolder());

		query.ShouldBe("/items?Own=own&Inherited=inherited");
	}

	[Fact]
	public async Task Public_static_properties_are_included()
	{
		// GetProperties() with no binding flags returns static properties as well as instance
		// ones, so a public static property on a request DTO silently lands in the query string.
		// Documented rather than endorsed.
		var query = await QueryStringProbe.PathAndQueryAsync(new StaticPropertyHolder());

		query.ShouldBe("/items?Shared=shared&Instance=instance");
	}

	[Fact]
	public async Task Each_property_getter_is_evaluated_exactly_once()
	{
		CountingPropertyHolder.Reads = 0;

		await QueryStringProbe.PathAndQueryAsync(new CountingPropertyHolder());

		CountingPropertyHolder.Reads.ShouldBe(1);
	}

	[Fact]
	public async Task An_indexer_property_throws_TargetParameterCountException()
	{
		// GetProperties() returns indexers, and GetValue is called without index arguments.
		// A request DTO carrying an indexer therefore cannot be sent at all.
		await Should.ThrowAsync<TargetParameterCountException>(() =>
			QueryStringProbe.PathAndQueryAsync(new IndexerHolder())
		);
	}

	[Fact]
	public async Task A_write_only_property_throws_ArgumentException()
	{
		var exception = await Should.ThrowAsync<ArgumentException>(() =>
			QueryStringProbe.PathAndQueryAsync(new WriteOnlyPropertyHolder())
		);

		exception.Message.ShouldContain("Get method was not found");
	}

	[Fact]
	public async Task A_getter_that_throws_surfaces_wrapped_in_TargetInvocationException()
	{
		// Reflection wraps it, so the caller has to unwrap InnerException to find out what
		// actually went wrong in their own DTO.
		var exception = await Should.ThrowAsync<TargetInvocationException>(() =>
			QueryStringProbe.PathAndQueryAsync(new ThrowingPropertyHolder())
		);

		exception
			.InnerException.ShouldBeOfType<InvalidOperationException>()
			.Message.ShouldBe("boom");
	}

	private sealed class IdHolder
	{
		public int Id { get; set; } = 1;
	}

	private class BaseHolder
	{
		public string Inherited { get; set; } = "inherited";
	}

	private sealed class DerivedHolder : BaseHolder
	{
		public string Own { get; set; } = "own";
	}

	private sealed class StaticPropertyHolder
	{
		public static string Shared { get; set; } = "shared";
		public string Instance { get; set; } = "instance";
	}

	private sealed class CountingPropertyHolder
	{
		public static int Reads;

		public string Value
		{
			get
			{
				Reads++;
				return "value";
			}
		}
	}

	private sealed class IndexerHolder
	{
		public string Name { get; set; } = "name";

		public string this[int index] => index.ToString();
	}

	private sealed class WriteOnlyPropertyHolder
	{
		public string Value
		{
			set { }
		}
	}

	private sealed class ThrowingPropertyHolder
	{
		public string Value => throw new InvalidOperationException("boom");
	}
}
