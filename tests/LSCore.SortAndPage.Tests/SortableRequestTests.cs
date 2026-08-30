using System.ComponentModel;
using System.Reflection;
using LSCore.Exceptions;
using LSCore.SortAndPage.Contracts;
using Shouldly;
using Xunit;

namespace LSCore.SortAndPage.Tests;

public class SortableRequestTests
{
	[Fact]
	public void Sortable_request_defaults_to_no_column_and_ascending()
	{
		var request = new LSCoreSortableRequest<TestSortColumn>();

		request.SortColumn.ShouldBeNull();
		request.SortDirection.ShouldBe(ListSortDirection.Ascending);
	}

	[Fact]
	public void Sortable_and_pageable_request_defaults_to_the_first_page_of_ten()
	{
		var request = new LSCoreSortableAndPageableRequest<TestSortColumn>();

		request.CurrentPage.ShouldBe(1);
		request.PageSize.ShouldBe(10);
		request.SortColumn.ShouldBeNull();
		request.SortDirection.ShouldBe(ListSortDirection.Ascending);
		request.MaxPageSize.ShouldBe(
			LSCoreSortableAndPageableRequest<TestSortColumn>.DefaultMaxPageSize
		);
		request.MaxPageSize.ShouldBe(1000);
	}

	[Fact]
	public void Validate_accepts_the_defaults() =>
		Should.NotThrow(() => new LSCoreSortableAndPageableRequest<TestSortColumn>().Validate());

	[Theory]
	[InlineData(1)]
	[InlineData(10)]
	[InlineData(999)]
	[InlineData(1000)] // the bound itself is allowed
	public void Validate_accepts_a_page_size_up_to_the_maximum(int pageSize) =>
		Should.NotThrow(() => SortAndPageTestData.Page(1, pageSize).Validate());

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	public void Validate_rejects_a_page_size_below_one(int pageSize)
	{
		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			SortAndPageTestData.Page(1, pageSize).Validate()
		);

		exception.Message.ShouldContain("PageSize");
		exception.Message.ShouldContain(pageSize.ToString());
	}

	[Theory]
	[InlineData(1001)]
	[InlineData(int.MaxValue)]
	public void Validate_rejects_a_page_size_above_the_maximum(int pageSize)
	{
		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			SortAndPageTestData.Page(1, pageSize).Validate()
		);

		exception.Message.ShouldContain("at most 1000");
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	public void Validate_rejects_a_current_page_below_one(int currentPage)
	{
		var exception = Should.Throw<LSCoreBadRequestException>(() =>
			SortAndPageTestData.Page(currentPage, 10).Validate()
		);

		exception.Message.ShouldContain("CurrentPage");
	}

	[Fact]
	public void Validate_accepts_any_current_page_at_or_above_one() =>
		Should.NotThrow(() => SortAndPageTestData.Page(int.MaxValue, 10).Validate());

	[Fact]
	public void Validate_honours_an_overridden_maximum_page_size()
	{
		var request = new SmallPagesRequest { PageSize = 6 };

		Should.Throw<LSCoreBadRequestException>(() => request.Validate());

		request.PageSize = 5;
		Should.NotThrow(() => request.Validate());
	}

	[Fact]
	public void Validate_applies_no_upper_bound_when_the_maximum_is_int_max_value() =>
		Should.NotThrow(() => new UnboundedPagesRequest { PageSize = int.MaxValue }.Validate());

	[Fact]
	public void Sort_column_type_parameter_permits_enums_and_rejects_reference_types()
	{
		var parameter = typeof(LSCoreSortableRequest<>).GetGenericArguments()[0];

		parameter
			.GenericParameterAttributes.HasFlag(
				GenericParameterAttributes.NotNullableValueTypeConstraint
			)
			.ShouldBeTrue();

		Should.NotThrow(() =>
			typeof(LSCoreSortableRequest<>).MakeGenericType(typeof(TestSortColumn))
		);
		Should.Throw<ArgumentException>(() =>
			typeof(LSCoreSortableRequest<>).MakeGenericType(typeof(string))
		);
	}

	[Fact]
	public void Sort_rule_keeps_the_expression_it_was_built_with()
	{
		var rule = SortAndPageTestData.SortRules[TestSortColumn.Name];

		rule.SortExpression.ShouldNotBeNull();
		rule.SortExpression.Compile()(SortAndPageTestData.Entity(1, "alpha")).ShouldBe("alpha");
	}

	private sealed class SmallPagesRequest : LSCoreSortableAndPageableRequest<TestSortColumn>
	{
		public override int MaxPageSize => 5;
	}

	private sealed class UnboundedPagesRequest : LSCoreSortableAndPageableRequest<TestSortColumn>
	{
		public override int MaxPageSize => int.MaxValue;
	}
}
