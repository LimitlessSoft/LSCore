using System.ComponentModel;
using LSCore.SortAndPage.Contracts;
using LSCore.TestKit.Data;

namespace LSCore.SortAndPage.Tests;

/// <summary>
/// The sort column enum the tests bind to. <see cref="Unmapped"/> is deliberately absent from
/// <see cref="SortAndPageTestData.SortRules"/>: it stands in for a valid-but-unmapped value a
/// client can put in the query string.
/// </summary>
public enum TestSortColumn
{
	Name,
	Rank,
	CreatedAt,
	Id,
	Unmapped,
}

public static class SortAndPageTestData
{
	public static readonly Dictionary<TestSortColumn, LSCoreSortRule<TestEntity>> SortRules = new()
	{
		[TestSortColumn.Name] = new(x => x.Name),
		[TestSortColumn.Rank] = new(x => x.Rank!),
		[TestSortColumn.CreatedAt] = new(x => x.CreatedAt),
		[TestSortColumn.Id] = new(x => x.Id),
	};

	public static readonly Dictionary<TestSortColumn, LSCoreSortRule<TestEntity>> NoSortRules =
		new();

	public static TestEntity Entity(
		long id,
		string name,
		int? rank = null,
		DateTime? createdAt = null
	) =>
		new()
		{
			Id = id,
			Name = name,
			Rank = rank,
			IsActive = true,
			CreatedAt =
				createdAt ?? new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(id),
			CreatedBy = 1,
		};

	/// <summary>
	/// <paramref name="count"/> rows named <c>item-01</c> upwards, with <c>Rank</c> and <c>Id</c>
	/// running in the same order, so a paged result can be checked against any of the three.
	/// </summary>
	public static List<TestEntity> Items(int count) =>
		Enumerable.Range(1, count).Select(i => Entity(i, $"item-{i:00}", i)).ToList();

	public static LSCoreSortableRequest<TestSortColumn> SortBy(
		TestSortColumn? column,
		ListSortDirection direction = ListSortDirection.Ascending
	) => new() { SortColumn = column, SortDirection = direction };

	public static LSCoreSortableAndPageableRequest<TestSortColumn> Page(
		int currentPage,
		int pageSize,
		TestSortColumn? column = null,
		ListSortDirection direction = ListSortDirection.Ascending
	) =>
		new()
		{
			CurrentPage = currentPage,
			PageSize = pageSize,
			SortColumn = column,
			SortDirection = direction,
		};
}
