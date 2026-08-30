using System.ComponentModel;
using LSCore.SortAndPage.Contracts;
using LSCore.TestKit.Data;
using Shouldly;
using Xunit;

namespace LSCore.SortAndPage.Tests;

/// <summary>
/// The <c>SortQuery</c> behaviour that has to hold whatever the source is. Run once against
/// LINQ-to-Objects and once against SQLite: the sort rules are
/// <c>Expression&lt;Func&lt;T, object&gt;&gt;</c>, so every value-type property reaches the
/// provider wrapped in a <c>Convert(...)</c> node, and only a real provider can prove that still
/// translates.
/// </summary>
public abstract class SortQueryTests(EntityQuerySource source) : IDisposable
{
	protected EntityQuerySource Source { get; } = source;

	/// <summary>Where this provider puts a null key in an ascending sort.</summary>
	protected abstract bool NullsSortFirstAscending { get; }

	/// <summary>
	/// The order this provider puts mixed-case names in. LINQ-to-Objects compares strings with
	/// the current culture, SQLite with its BINARY collation, so the two disagree -- sorting a
	/// name column is one of the few places an in-memory test lies about production.
	/// </summary>
	protected abstract string[] MixedCaseNamesAscending { get; }

	public void Dispose() => Source.Dispose();

	private static readonly List<TestEntity> Rows =
	[
		SortAndPageTestData.Entity(1, "delta", 3),
		SortAndPageTestData.Entity(2, "alpha", 1),
		SortAndPageTestData.Entity(3, "echo", 5),
		SortAndPageTestData.Entity(4, "bravo", 2),
		SortAndPageTestData.Entity(5, "charlie", 4),
	];

	[Fact]
	public void SortQuery_returns_the_source_untouched_when_no_column_is_requested()
	{
		var source = Source.Seed(Rows);

		var sorted = source.SortQuery(
			SortAndPageTestData.SortBy(null),
			SortAndPageTestData.SortRules
		);

		sorted.ShouldBeSameAs(source);
	}

	[Fact]
	public void SortQuery_orders_ascending_by_the_mapped_expression()
	{
		var sorted = Source
			.Seed(Rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Name).ShouldBe(["alpha", "bravo", "charlie", "delta", "echo"]);
	}

	[Fact]
	public void SortQuery_orders_descending_when_the_direction_says_so()
	{
		var sorted = Source
			.Seed(Rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Name, ListSortDirection.Descending),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Name).ShouldBe(["echo", "delta", "charlie", "bravo", "alpha"]);
	}

	[Fact]
	public void SortQuery_treats_an_undefined_direction_as_ascending()
	{
		// The implementation tests only for Descending, so anything else -- including a value
		// never declared on the enum, which model binding will happily produce -- sorts ascending.
		var sorted = Source
			.Seed(Rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Name, (ListSortDirection)42),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Name).ShouldBe(["alpha", "bravo", "charlie", "delta", "echo"]);
	}

	[Fact]
	public void SortQuery_throws_when_the_requested_column_has_no_rule()
	{
		// Documents a wart: SortColumn is client-supplied and reaches the dictionary indexer
		// unguarded, so ?sortColumn=Unmapped is a 500 rather than a 400.
		var source = Source.Seed(Rows);

		Should.Throw<KeyNotFoundException>(() =>
			source.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Unmapped),
				SortAndPageTestData.SortRules
			)
		);
	}

	[Fact]
	public void SortQuery_throws_when_the_rule_dictionary_is_empty()
	{
		var source = Source.Seed(Rows);

		Should.Throw<KeyNotFoundException>(() =>
			source.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Name),
				SortAndPageTestData.NoSortRules
			)
		);
	}

	[Fact]
	public void SortQuery_orders_by_a_boxed_value_type_property()
	{
		var sorted = Source
			.Seed(Rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Rank, ListSortDirection.Descending),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Rank).ShouldBe([5, 4, 3, 2, 1]);
	}

	[Fact]
	public void SortQuery_orders_by_a_long_key()
	{
		var sorted = Source
			.Seed(Rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Id),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Id).ShouldBe([1L, 2L, 3L, 4L, 5L]);
	}

	[Fact]
	public void SortQuery_orders_by_a_date_time_property()
	{
		var rows = new List<TestEntity>
		{
			SortAndPageTestData.Entity(1, "newest", createdAt: new DateTime(2024, 6, 1)),
			SortAndPageTestData.Entity(2, "oldest", createdAt: new DateTime(2020, 1, 1)),
			SortAndPageTestData.Entity(3, "middle", createdAt: new DateTime(2022, 3, 15)),
		};

		var sorted = Source
			.Seed(rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.CreatedAt),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Name).ShouldBe(["oldest", "middle", "newest"]);
	}

	[Fact]
	public void SortQuery_puts_nulls_where_the_provider_puts_them()
	{
		var rows = new List<TestEntity>
		{
			SortAndPageTestData.Entity(1, "ranked-high", 2),
			SortAndPageTestData.Entity(2, "unranked"),
			SortAndPageTestData.Entity(3, "ranked-low", 1),
		};

		var ascending = Source
			.Seed(rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Rank),
				SortAndPageTestData.SortRules
			)
			.Select(x => x.Name)
			.ToList();

		var expected = NullsSortFirstAscending
			? new[] { "unranked", "ranked-low", "ranked-high" }
			: new[] { "ranked-low", "ranked-high", "unranked" };

		ascending.ShouldBe(expected);
	}

	[Fact]
	public void SortQuery_orders_strings_with_the_providers_own_collation()
	{
		var rows = new List<TestEntity>
		{
			SortAndPageTestData.Entity(1, "Beta"),
			SortAndPageTestData.Entity(2, "alpha"),
			SortAndPageTestData.Entity(3, "Gamma"),
		};

		var sorted = Source
			.Seed(rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Name).ShouldBe(MixedCaseNamesAscending);
	}
}

public sealed class SortQueryObjectsTests() : SortQueryTests(new ObjectsQuerySource())
{
	protected override bool NullsSortFirstAscending => true;

	// Comparer<object>.Default falls through to string.CompareTo, which is culture-sensitive and
	// puts "alpha" before "Beta".
	protected override string[] MixedCaseNamesAscending => ["alpha", "Beta", "Gamma"];

	[Fact]
	public void SortQuery_is_stable_for_equal_keys()
	{
		// Enumerable.OrderBy is documented as a stable sort; no relational provider promises this.
		var rows = new List<TestEntity>
		{
			SortAndPageTestData.Entity(1, "tie", 1),
			SortAndPageTestData.Entity(2, "tie", 1),
			SortAndPageTestData.Entity(3, "tie", 1),
		};

		var sorted = Source
			.Seed(rows)
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Rank),
				SortAndPageTestData.SortRules
			);

		sorted.Select(x => x.Id).ShouldBe([1L, 2L, 3L]);
	}

	[Fact]
	public void SortQuery_orders_by_an_enum_property()
	{
		// Enum columns only exist on the in-memory shape: the TestKit entity has none to map.
		var rows = new[]
		{
			new EnumRow(Level.High),
			new EnumRow(Level.Low),
			new EnumRow(Level.Medium),
		}.AsQueryable();

		var rules = new Dictionary<TestSortColumn, LSCoreSortRule<EnumRow>>
		{
			[TestSortColumn.Rank] = new(x => x.Level),
		};

		var sorted = rows.SortQuery(SortAndPageTestData.SortBy(TestSortColumn.Rank), rules);

		sorted.Select(x => x.Level).ShouldBe([Level.Low, Level.Medium, Level.High]);
	}

	private enum Level
	{
		Low = 0,
		Medium = 1,
		High = 2,
	}

	private sealed class EnumRow(Level level)
	{
		public Level Level { get; } = level;
	}
}

public sealed class SortQuerySqliteTests() : SortQueryTests(new SqliteQuerySource())
{
	protected override bool NullsSortFirstAscending => true;

	// SQLite's default BINARY collation compares byte values, so every upper-case name sorts
	// before every lower-case one -- the opposite of what the LINQ-to-Objects test above sees.
	protected override string[] MixedCaseNamesAscending => ["Beta", "Gamma", "alpha"];
}
