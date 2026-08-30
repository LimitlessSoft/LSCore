using LSCore.SortAndPage.Contracts;
using Shouldly;
using Xunit;

namespace LSCore.SortAndPage.Tests;

public class LSCorePaginationDataTests
{
	[Theory]
	[InlineData(1, 10, 1)]
	[InlineData(9, 10, 1)]
	[InlineData(10, 10, 1)] // exact boundary: no empty trailing page
	[InlineData(11, 10, 2)]
	[InlineData(100, 7, 15)]
	[InlineData(1, 1, 1)]
	[InlineData(3, 1, 3)]
	[InlineData(7, 100, 1)]
	public void TotalPages_returns_the_ceiling_of_the_division(
		int totalCount,
		int pageSize,
		int expected
	) => new LSCorePaginationData(1, pageSize, totalCount).TotalPages.ShouldBe(expected);

	[Theory]
	[InlineData(0, 10)]
	[InlineData(0, 1)]
	[InlineData(-10, 10)]
	[InlineData(int.MinValue, 10)]
	public void TotalPages_returns_zero_for_a_non_positive_total_count(
		int totalCount,
		int pageSize
	) => new LSCorePaginationData(1, pageSize, totalCount).TotalPages.ShouldBe(0);

	[Theory]
	[InlineData(10, 0)]
	[InlineData(10, -5)]
	[InlineData(10, int.MinValue)]
	[InlineData(0, 0)]
	public void TotalPages_returns_zero_for_a_non_positive_page_size(
		int totalCount,
		int pageSize
	) => new LSCorePaginationData(1, pageSize, totalCount).TotalPages.ShouldBe(0);

	[Theory]
	[InlineData(int.MaxValue, 1, int.MaxValue)]
	[InlineData(int.MaxValue, 10, 214748365)]
	[InlineData(int.MaxValue, int.MaxValue, 1)]
	public void TotalPages_does_not_overflow_at_the_extremes(
		int totalCount,
		int pageSize,
		int expected
	) => new LSCorePaginationData(1, pageSize, totalCount).TotalPages.ShouldBe(expected);

	[Fact]
	public void TotalPages_is_computed_from_the_current_values_not_captured_at_construction()
	{
		var original = new LSCorePaginationData(1, 10, 25);

		var resized = original with { PageSize = 5 };

		original.TotalPages.ShouldBe(3);
		resized.TotalPages.ShouldBe(5);
	}

	[Fact]
	public void Records_with_the_same_values_are_equal()
	{
		var left = new LSCorePaginationData(2, 10, 25);
		var right = new LSCorePaginationData(2, 10, 25);

		left.ShouldBe(right);
		left.GetHashCode().ShouldBe(right.GetHashCode());
		(left == right).ShouldBeTrue();
	}

	[Fact]
	public void Records_differing_in_any_component_are_not_equal()
	{
		var data = new LSCorePaginationData(2, 10, 25);

		data.ShouldNotBe(data with { Page = 3 });
		data.ShouldNotBe(data with { PageSize = 11 });
		data.ShouldNotBe(data with { TotalCount = 26 });
	}

	[Fact]
	public void Positional_components_are_exposed_in_declaration_order()
	{
		var data = new LSCorePaginationData(2, 10, 25);

		data.Page.ShouldBe(2);
		data.PageSize.ShouldBe(10);
		data.TotalCount.ShouldBe(25);
	}
}
