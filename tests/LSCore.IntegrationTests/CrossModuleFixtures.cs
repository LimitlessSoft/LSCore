using FluentValidation;
using LSCore.Mapper.Contracts;
using LSCore.SortAndPage.Contracts;
using LSCore.TestKit.Data;
using LSCore.Validation.Domain;

namespace LSCore.IntegrationTests;

/// <summary>
/// The request the cross-module pipelines validate. Kept separate from the paging request below
/// because <c>LSCoreSortableAndPageableRequest</c> declares its own <c>Validate</c>, which would
/// hide the LSCore.Validation extension of the same name.
/// </summary>
public class SearchRequest
{
	public string? NameContains { get; set; }
}

public class SearchRequestValidator : LSCoreValidatorBase<SearchRequest>
{
	public SearchRequestValidator() => RuleFor(x => x.NameContains).NotEmpty().MinimumLength(2);
}

public enum TestEntitySortColumn
{
	Id,
	Name,
}

public class TestEntityQuery : LSCoreSortableAndPageableRequest<TestEntitySortColumn>;

public class TestEntityDto
{
	public long Id { get; set; }
	public string Name { get; set; } = string.Empty;
}

public class TestEntityDtoMapper : ILSCoreMapper<TestEntity, TestEntityDto>
{
	public TestEntityDto ToMapped(TestEntity source) =>
		new() { Id = source.Id, Name = source.Name };
}

/// <summary>A destination deliberately left without a mapper, for the unregistered-mapper path.</summary>
public class UnmappedDto
{
	public long Id { get; set; }
}

public static class TestEntitySortRules
{
	public static readonly Dictionary<TestEntitySortColumn, LSCoreSortRule<TestEntity>> Rules =
		new()
		{
			{ TestEntitySortColumn.Id, new LSCoreSortRule<TestEntity>(x => x.Id) },
			{ TestEntitySortColumn.Name, new LSCoreSortRule<TestEntity>(x => x.Name) },
		};
}
