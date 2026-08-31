using System.ComponentModel;
using CsCheck;
using LSCore.SortAndPage.Contracts;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// Sorting stated the way a sort is specified: the result is a permutation of the input, and it
/// is ordered by the rule. Everything else -- which rows come out where -- follows from those two.
///
/// <para>
/// The oracle compares keys with <see cref="Comparer{T}.Default"/> over <see cref="object"/>,
/// because that is what LINQ to Objects uses once a sort rule's
/// <c>Expression&lt;Func&lt;T, object&gt;&gt;</c> has boxed the key. Against a relational provider
/// the collation is the database's, which is why these properties run in memory only.
/// </para>
/// </summary>
public class SortingProperties
{
	private static readonly Gen<SortedItem[]> Items = Gen.Select(
			Gen.Int[-5, 5].Nullable(),
			Gen.String[Gen.Char["abAB "], 0, 3]
		)
		.Array[0, 40]
		.Select(rows =>
			rows.Select((row, index) => new SortedItem(index, row.Item1, row.Item2)).ToArray()
		);

	private static readonly Gen<SortedItemColumn> Columns = Gen.Enum<SortedItemColumn>();

	/// <summary>
	/// Undefined directions are generated on purpose: <see cref="ListSortDirection"/> is bound
	/// straight from the query string, so a client can send <c>sortDirection=42</c>. Anything that
	/// is not <see cref="ListSortDirection.Descending"/> sorts ascending.
	/// </summary>
	private static readonly Gen<ListSortDirection> Directions = Gen.OneOfConst(
		ListSortDirection.Ascending,
		ListSortDirection.Descending,
		(ListSortDirection)42
	);

	[Fact]
	public void Sorting_returns_a_permutation_of_the_input()
	{
		Gen.Select(Items, Columns, Directions)
			.Sample(
				(items, column, direction) =>
					Sort(items, column, direction)
						.Select(x => x.Index)
						.Order()
						.ShouldBe(items.Select(x => x.Index).Order()),
				iter: Iterations.Pure
			);
	}

	[Fact]
	public void Sorting_orders_the_result_by_the_requested_rule()
	{
		Gen.Select(Items, Columns, Directions)
			.Sample(
				(items, column, direction) =>
				{
					var keys = Sort(items, column, direction).Select(Key(column)).ToList();
					var descending = direction == ListSortDirection.Descending;

					foreach (var (left, right) in keys.Zip(keys.Skip(1)))
					{
						var comparison = Math.Sign(Comparer<object>.Default.Compare(left, right));
						(descending ? -comparison : comparison).ShouldBeLessThanOrEqualTo(0);
					}
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// Rows with equal keys keep the order they arrived in. LINQ to Objects guarantees a stable
	/// sort; a relational provider does not, which is the reason a page of equal-keyed rows can
	/// differ between a unit test and production.
	/// </summary>
	[Fact]
	public void Sorting_is_stable_for_rows_with_equal_keys()
	{
		Gen.Select(Items, Columns, Directions)
			.Sample(
				(items, column, direction) =>
				{
					foreach (var group in Sort(items, column, direction).GroupBy(Key(column)))
						group.Select(x => x.Index).ShouldBe(group.Select(x => x.Index).Order());
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// With no sort column the source is handed back untouched -- the same instance, not an
	/// equivalent sequence -- so an unsorted query is never given an <c>ORDER BY</c> it did not
	/// ask for.
	/// </summary>
	[Fact]
	public void A_request_without_a_sort_column_returns_the_source_unchanged()
	{
		Gen.Select(Items, Directions)
			.Sample(
				(items, direction) =>
				{
					var source = items.AsQueryable();

					source
						.SortQuery(
							new LSCoreSortableRequest<SortedItemColumn>
							{
								SortColumn = null,
								SortDirection = direction,
							},
							SortRules
						)
						.ShouldBeSameAs(source);
				},
				iter: Iterations.Pure
			);
	}

	private static List<SortedItem> Sort(
		SortedItem[] items,
		SortedItemColumn column,
		ListSortDirection direction
	) =>
		[
			.. items
				.AsQueryable()
				.SortQuery(
					new LSCoreSortableRequest<SortedItemColumn>
					{
						SortColumn = column,
						SortDirection = direction,
					},
					SortRules
				),
		];

	/// <summary>The same key the sort rule projects, boxed the same way the expression boxes it.</summary>
	private static Func<SortedItem, object> Key(SortedItemColumn column) =>
		SortRules[column].SortExpression.Compile();

	private static readonly Dictionary<SortedItemColumn, LSCoreSortRule<SortedItem>> SortRules =
		new()
		{
			[SortedItemColumn.Index] = new(x => x.Index),
			[SortedItemColumn.Rank] = new(x => x.Rank!),
			[SortedItemColumn.Name] = new(x => x.Name),
		};

	private sealed record SortedItem(int Index, int? Rank, string Name);

	private enum SortedItemColumn
	{
		Index,
		Rank,
		Name,
	}
}
