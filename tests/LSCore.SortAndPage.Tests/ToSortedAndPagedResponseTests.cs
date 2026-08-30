using System.Collections;
using LSCore.Exceptions;
using LSCore.SortAndPage.Contracts;
using LSCore.SortAndPage.Domain;
using LSCore.TestKit.Data;
using Shouldly;
using Xunit;

namespace LSCore.SortAndPage.Tests;

public abstract class ToSortedAndPagedResponseTests(EntityQuerySource source) : IDisposable
{
	protected EntityQuerySource Source { get; } = source;

	public void Dispose() => Source.Dispose();

	private IQueryable<TestEntity> Items(int count) =>
		Source.Seed(SortAndPageTestData.Items(count));

	[Fact]
	public void Response_carries_the_requested_paging_and_the_unpaged_total()
	{
		var response = Items(25)
			.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(2, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		response.Pagination.ShouldNotBeNull();
		response.Pagination.Page.ShouldBe(2);
		response.Pagination.PageSize.ShouldBe(10);
		response.Pagination.TotalCount.ShouldBe(25);
		response.Pagination.TotalPages.ShouldBe(3);
	}

	[Fact]
	public void Response_payload_is_the_paged_slice()
	{
		var response = Items(25)
			.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(3, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		response.Payload.ShouldNotBeNull();
		response
			.Payload.Select(x => x.Name)
			.ShouldBe(new[] { "item-21", "item-22", "item-23", "item-24", "item-25" });
	}

	[Fact]
	public void Response_payload_and_pagination_are_never_null()
	{
		// Both are declared nullable on the response but the extension always assigns them.
		var response = Items(0)
			.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(1, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		response.Payload.ShouldNotBeNull().ShouldBeEmpty();
		response.Pagination.ShouldNotBeNull().TotalCount.ShouldBe(0);
		response.Pagination.TotalPages.ShouldBe(0);
	}

	[Fact]
	public void Response_reports_a_total_the_pages_actually_add_up_to()
	{
		var request = SortAndPageTestData.Page(1, 7, TestSortColumn.Name);
		var source = Items(25);

		var first = source.ToSortedAndPagedResponse(request, SortAndPageTestData.SortRules);
		var collected = new List<string>(first.Payload!.Select(x => x.Name));

		for (var page = 2; page <= first.Pagination!.TotalPages; page++)
		{
			request.CurrentPage = page;
			collected.AddRange(
				source
					.ToSortedAndPagedResponse(request, SortAndPageTestData.SortRules)
					.Payload!.Select(x => x.Name)
			);
		}

		first.Pagination.TotalPages.ShouldBe(4);
		collected.Count.ShouldBe(first.Pagination.TotalCount);
		collected.ShouldBeUnique();
	}

	[Theory]
	[InlineData(0, 10)]
	[InlineData(1, 0)]
	[InlineData(1, -1)]
	[InlineData(1, 1001)]
	public void Response_rejects_a_request_that_cannot_be_paged(int currentPage, int pageSize)
	{
		var source = Items(5);

		Should.Throw<LSCoreBadRequestException>(() =>
			source.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(currentPage, pageSize, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			)
		);
	}

	[Fact]
	public void Mapped_response_projects_every_element()
	{
		var response = Items(5)
			.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(1, 3, TestSortColumn.Name),
				SortAndPageTestData.SortRules,
				x => x.Name.ToUpperInvariant()
			);

		response.Payload.ShouldBe(new[] { "ITEM-01", "ITEM-02", "ITEM-03" });
	}

	[Fact]
	public void Mapped_response_produces_the_same_pagination_as_the_unmapped_one()
	{
		var source = Items(25);
		var request = SortAndPageTestData.Page(2, 10, TestSortColumn.Name);

		var unmapped = source.ToSortedAndPagedResponse(request, SortAndPageTestData.SortRules);
		var mapped = source.ToSortedAndPagedResponse(
			request,
			SortAndPageTestData.SortRules,
			x => x.Name
		);

		mapped.Pagination.ShouldBe(unmapped.Pagination);
		mapped.Payload.ShouldBe(unmapped.Payload!.Select(x => x.Name));
	}

	[Fact]
	public void Mapped_response_propagates_an_exception_from_the_map()
	{
		var source = Items(5);

		Should.Throw<InvalidOperationException>(() =>
			source.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(1, 3, TestSortColumn.Name),
				SortAndPageTestData.SortRules,
				TestEntity (_) => throw new InvalidOperationException("map blew up")
			)
		);
	}

	[Fact]
	public void Mapped_response_keeps_the_nulls_the_map_returns()
	{
		var response = Items(3)
			.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(1, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules,
				string? (x) => x.Name == "item-02" ? null : x.Name
			);

		response.Payload.ShouldBe(new[] { "item-01", null, "item-03" });
	}
}

public sealed class ToSortedAndPagedResponseObjectsTests()
	: ToSortedAndPagedResponseTests(new ObjectsQuerySource())
{
	[Fact]
	public void Response_total_can_disagree_with_the_payload_it_returns()
	{
		// Documents a wart. Count() and the paged fetch are two separate executions with nothing
		// holding them together, so a row that lands between them is missing from TotalCount but
		// present in Payload. This source appends a row once its first enumeration finishes,
		// which is exactly that race, made deterministic.
		var rows = SortAndPageTestData.Items(3);
		var source = new GrowsAfterFirstEnumeration<TestEntity>(
			rows,
			SortAndPageTestData.Entity(4, "item-04", 4)
		).AsQueryable();

		var response = source.ToSortedAndPagedResponse(
			SortAndPageTestData.Page(1, 10, TestSortColumn.Name),
			SortAndPageTestData.SortRules
		);

		response.Pagination!.TotalCount.ShouldBe(3);
		response.Payload!.Count.ShouldBe(4);
	}

	/// <summary>
	/// Appends one row the first time it is enumerated to the end, standing in for a concurrent
	/// insert arriving between the count query and the page query.
	/// </summary>
	private sealed class GrowsAfterFirstEnumeration<T>(List<T> rows, T late) : IEnumerable<T>
	{
		private bool _appended;

		public IEnumerator<T> GetEnumerator()
		{
			foreach (var row in rows.ToList())
				yield return row;

			if (_appended)
				yield break;

			_appended = true;
			rows.Add(late);
		}

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}

public sealed class ToSortedAndPagedResponseSqliteTests()
	: ToSortedAndPagedResponseTests(new SqliteQuerySource());
