using CsCheck;
using LSCore.SortAndPage.Contracts;
using LSCore.SortAndPage.Domain;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// The paging arithmetic and the paging walk, stated as laws rather than as sampled examples.
/// <see cref="LSCore.SortAndPage.Tests"/> pins the individual cases; these say what has to hold
/// for every input the generators can reach.
/// </summary>
public class PaginationProperties
{
	private static readonly Gen<int> AnyTotalCount = Gen.Int[0, int.MaxValue];
	private static readonly Gen<int> AnyPageSize = Gen.Int[1, int.MaxValue];

	/// <summary>
	/// The ceiling law. The model is computed in <see cref="decimal"/>, which represents every
	/// <see cref="int"/> ratio exactly, so it is an independent oracle rather than a restatement
	/// of the integer arithmetic under test.
	/// </summary>
	[Fact]
	public void TotalPages_is_the_ceiling_of_total_count_over_page_size()
	{
		Gen.Select(AnyTotalCount, AnyPageSize)
			.Sample(
				(totalCount, pageSize) =>
					new LSCorePaginationData(1, pageSize, totalCount).TotalPages.ShouldBe(
						(int)Math.Ceiling((decimal)totalCount / pageSize)
					),
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// The covering law, stated without a ceiling at all: the pages are exactly enough to hold
	/// every row, and dropping one would leave rows unreachable. Arithmetic is widened to
	/// <see cref="long"/> because <c>TotalPages * PageSize</c> overflows an <see cref="int"/> for
	/// most of the generated range.
	/// </summary>
	[Fact]
	public void TotalPages_is_the_smallest_page_count_that_covers_every_row()
	{
		Gen.Select(AnyTotalCount, AnyPageSize)
			.Sample(
				(totalCount, pageSize) =>
				{
					long totalPages = new LSCorePaginationData(1, pageSize, totalCount).TotalPages;

					(totalPages * pageSize).ShouldBeGreaterThanOrEqualTo(totalCount);
					((totalPages - 1) * pageSize).ShouldBeLessThan(totalCount);
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// Both degenerate inputs collapse to zero pages instead of throwing or reporting a negative
	/// count. The record is constructible with any values -- it is a plain positional record bound
	/// straight from a response body -- so this is a real input range, not a theoretical one.
	/// </summary>
	[Fact]
	public void TotalPages_is_zero_whenever_the_page_size_or_the_total_is_not_positive()
	{
		Gen.Select(Gen.Int[int.MinValue, 0], Gen.Int)
			.Sample(
				(nonPositive, other) =>
				{
					new LSCorePaginationData(1, other, nonPositive).TotalPages.ShouldBe(0);
					new LSCorePaginationData(1, nonPositive, other).TotalPages.ShouldBe(0);
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// Walking every page of a source reproduces it exactly once: no row is skipped and none is
	/// served twice. This is the property the off-by-one in a <c>Skip</c>/<c>Take</c> pair breaks
	/// and an example at a single page size does not catch.
	/// </summary>
	[Fact]
	public void Concatenating_every_page_reproduces_the_source_exactly_once()
	{
		Gen.Select(Gen.Int[0, 200], Gen.Int[1, 25])
			.Sample(
				(itemCount, pageSize) =>
				{
					var source = Items(itemCount);
					var totalPages = new LSCorePaginationData(1, pageSize, itemCount).TotalPages;

					var walked = Enumerable
						.Range(1, totalPages)
						.SelectMany(page => Page(source, page, pageSize))
						.ToList();

					walked.Select(x => x.Id).ShouldBe(source.Select(x => x.Id));
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// Every page except possibly the last is full, and the last is never empty when there is
	/// anything to serve. Together with the concatenation law this pins the whole page shape.
	/// </summary>
	[Fact]
	public void Every_page_but_the_last_is_full_and_the_last_is_never_empty()
	{
		Gen.Select(Gen.Int[1, 200], Gen.Int[1, 25])
			.Sample(
				(itemCount, pageSize) =>
				{
					var source = Items(itemCount);
					var totalPages = new LSCorePaginationData(1, pageSize, itemCount).TotalPages;

					for (var page = 1; page < totalPages; page++)
						Page(source, page, pageSize).Count.ShouldBe(pageSize);

					Page(source, totalPages, pageSize)
						.Count.ShouldBe(itemCount - (totalPages - 1) * pageSize);
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// Asking for a page past the end yields nothing and does not throw.
	///
	/// <para>
	/// The generated page is bounded so that <c>(CurrentPage - 1) * PageSize</c> stays inside an
	/// <see cref="int"/>. Past that bound the property is false, and deliberately so: the
	/// multiplication is unchecked, the negative result is clamped to zero by every provider, and
	/// an absurd page number silently serves page one. That case is pinned as an example in
	/// <c>LSCore.SortAndPage.Tests.SortAndPageQueryTests</c>, so it is excluded here rather than
	/// left to fail one run in a hundred.
	/// </para>
	/// </summary>
	[Fact]
	public void Any_page_past_the_end_is_empty()
	{
		Gen.Select(Gen.Int[0, 100], Gen.Int[1, 25], Gen.Int[1, 1000])
			.Sample(
				(itemCount, pageSize, pagesBeyond) =>
				{
					var source = Items(itemCount);
					var totalPages = new LSCorePaginationData(1, pageSize, itemCount).TotalPages;

					Page(source, totalPages + pagesBeyond, pageSize).ShouldBeEmpty();
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// <c>ToSortedAndPagedResponse</c> reports the size of the whole source, not of the page it
	/// returns, and echoes the page coordinates it was asked for without clamping them.
	/// </summary>
	[Fact]
	public void The_response_reports_the_unpaged_total_and_echoes_the_requested_coordinates()
	{
		Gen.Select(Gen.Int[0, 100], Gen.Int[1, 25], Gen.Int[1, 20])
			.Sample(
				(itemCount, pageSize, page) =>
				{
					var response = Items(itemCount)
						.AsQueryable()
						.ToSortedAndPagedResponse(Request(page, pageSize), SortRules);

					var pagination = response.Pagination.ShouldNotBeNull();
					pagination.TotalCount.ShouldBe(itemCount);
					pagination.Page.ShouldBe(page);
					pagination.PageSize.ShouldBe(pageSize);
					response.Payload.ShouldNotBeNull().Count.ShouldBeLessThanOrEqualTo(pageSize);
				},
				iter: Iterations.Pure
			);
	}

	private static List<PagedItem> Items(int count) =>
		[.. Enumerable.Range(1, count).Select(i => new PagedItem(i))];

	private static List<PagedItem> Page(IEnumerable<PagedItem> source, int page, int pageSize) =>
		[.. source.AsQueryable().SortAndPageQuery(Request(page, pageSize), SortRules)];

	private static LSCoreSortableAndPageableRequest<PagedItemColumn> Request(
		int page,
		int pageSize
	) =>
		new()
		{
			CurrentPage = page,
			PageSize = pageSize,
			SortColumn = PagedItemColumn.Id,
		};

	private static readonly Dictionary<PagedItemColumn, LSCoreSortRule<PagedItem>> SortRules = new()
	{
		[PagedItemColumn.Id] = new(x => x.Id),
	};

	private sealed record PagedItem(int Id);

	private enum PagedItemColumn
	{
		Id,
	}
}
