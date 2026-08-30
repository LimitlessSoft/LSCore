using System.ComponentModel;
using LSCore.Exceptions;
using LSCore.SortAndPage.Contracts;
using LSCore.TestKit.Data;
using Shouldly;
using Xunit;

namespace LSCore.SortAndPage.Tests;

/// <summary>
/// <c>SortAndPageQuery</c> against both a LINQ-to-Objects source and a real provider: negative or
/// overflowing <c>Skip</c> arguments are exactly the kind of thing the two disagree about.
/// </summary>
public abstract class SortAndPageQueryTests(EntityQuerySource source) : IDisposable
{
	protected EntityQuerySource Source { get; } = source;

	public void Dispose() => Source.Dispose();

	private IQueryable<TestEntity> Items(int count) =>
		Source.Seed(SortAndPageTestData.Items(count));

	[Theory]
	[InlineData(1, 3, new[] { "item-01", "item-02", "item-03" })]
	[InlineData(2, 3, new[] { "item-04", "item-05", "item-06" })]
	[InlineData(3, 3, new[] { "item-07", "item-08", "item-09" })]
	[InlineData(4, 3, new[] { "item-10" })] // the last page carries only the remainder
	public void SortAndPageQuery_returns_the_requested_slice(
		int currentPage,
		int pageSize,
		string[] expected
	)
	{
		var paged = Items(10)
			.SortAndPageQuery(
				SortAndPageTestData.Page(currentPage, pageSize, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		paged.Select(x => x.Name).ShouldBe(expected);
	}

	[Fact]
	public void SortAndPageQuery_returns_the_whole_source_when_the_page_is_larger_than_it()
	{
		var paged = Items(10)
			.SortAndPageQuery(
				SortAndPageTestData.Page(1, 50, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		paged.Select(x => x.Name).ShouldBe(SortAndPageTestData.Items(10).Select(x => x.Name));
	}

	[Theory]
	[InlineData(5, 3)]
	[InlineData(100, 10)]
	[InlineData(2, 1000)]
	public void SortAndPageQuery_returns_nothing_past_the_end(int currentPage, int pageSize) =>
		Items(10)
			.SortAndPageQuery(
				SortAndPageTestData.Page(currentPage, pageSize, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			)
			.ShouldBeEmpty();

	[Fact]
	public void SortAndPageQuery_sorts_before_it_pages()
	{
		var paged = Items(10)
			.SortAndPageQuery(
				SortAndPageTestData.Page(2, 3, TestSortColumn.Name, ListSortDirection.Descending),
				SortAndPageTestData.SortRules
			);

		paged.Select(x => x.Name).ShouldBe(new[] { "item-07", "item-06", "item-05" });
	}

	[Fact]
	public void SortAndPageQuery_pages_an_unsorted_source_without_ordering_it()
	{
		// No ORDER BY reaches the database when SortColumn is null, so which rows land on which
		// page is whatever the storage engine feels like. See GeneratedSqlTests for the SQL.
		var paged = Items(10)
			.SortAndPageQuery(SortAndPageTestData.Page(2, 4), SortAndPageTestData.SortRules);

		paged.ToList().Count.ShouldBe(4);
	}

	[Fact]
	public void SortAndPageQuery_pages_walk_the_whole_sequence_exactly_once()
	{
		var source = Items(10);

		var walked = Enumerable
			.Range(1, 4)
			.SelectMany(page =>
				source
					.SortAndPageQuery(
						SortAndPageTestData.Page(page, 3, TestSortColumn.Name),
						SortAndPageTestData.SortRules
					)
					.Select(x => x.Name)
					.ToList()
			)
			.ToList();

		walked.ShouldBe(SortAndPageTestData.Items(10).Select(x => x.Name));
	}

	[Theory]
	[InlineData(0, 10)]
	[InlineData(-1, 10)]
	[InlineData(1, 0)]
	[InlineData(1, -5)]
	[InlineData(1, 1001)]
	public void SortAndPageQuery_rejects_a_request_that_cannot_be_paged(
		int currentPage,
		int pageSize
	)
	{
		var source = Items(10);

		Should.Throw<LSCoreBadRequestException>(() =>
			source.SortAndPageQuery(
				SortAndPageTestData.Page(currentPage, pageSize, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			)
		);
	}

	[Fact]
	public void SortAndPageQuery_validates_before_it_touches_the_sort_rules()
	{
		// Validation runs first, so a bad page size surfaces as a 400 even when the sort column is
		// also unmapped -- the KeyNotFoundException never gets the chance to fire.
		var source = Items(10);

		Should.Throw<LSCoreBadRequestException>(() =>
			source.SortAndPageQuery(
				SortAndPageTestData.Page(0, 0, TestSortColumn.Unmapped),
				SortAndPageTestData.SortRules
			)
		);
	}

	[Fact]
	public void SortAndPageQuery_silently_serves_page_one_when_the_skip_overflows()
	{
		// Documents a wart. Validate() only rejects CurrentPage < 1, and
		// (300_000_000 - 1) * 10 overflows int in an unchecked context to a negative number, so
		// Skip() is handed -1294967306. Both LINQ-to-Objects and SQLite clamp a negative skip to
		// zero, which turns an absurd page number into a confident-looking first page.
		var skip = unchecked((300_000_000 - 1) * 10);
		skip.ShouldBeLessThan(0);

		var paged = Items(10)
			.SortAndPageQuery(
				SortAndPageTestData.Page(300_000_000, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		paged.Select(x => x.Name).ShouldBe(SortAndPageTestData.Items(10).Select(x => x.Name));
	}

	[Fact]
	public void SortAndPageQuery_returns_nothing_for_an_empty_source() =>
		Items(0)
			.SortAndPageQuery(
				SortAndPageTestData.Page(1, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			)
			.ShouldBeEmpty();
}

public sealed class SortAndPageQueryObjectsTests()
	: SortAndPageQueryTests(new ObjectsQuerySource());

public sealed class SortAndPageQuerySqliteTests() : SortAndPageQueryTests(new SqliteQuerySource());
