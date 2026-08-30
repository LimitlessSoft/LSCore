using LSCore.Exceptions;
using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class RepositoryReadTests : RepositoryTestBase
{
	[Fact]
	public void GetOrDefault_when_entity_is_active_returns_it()
	{
		var seeded = Seed("active");

		var result = CreateRepository().GetOrDefault(seeded.Id);

		result.ShouldNotBeNull();
		result.Id.ShouldBe(seeded.Id);
		result.Name.ShouldBe("active");
	}

	[Fact]
	public void GetOrDefault_when_id_does_not_exist_returns_null() =>
		CreateRepository().GetOrDefault(9999).ShouldBeNull();

	[Fact]
	public void GetOrDefault_when_entity_is_soft_deleted_returns_null()
	{
		var seeded = Seed(isActive: false);

		CreateRepository().GetOrDefault(seeded.Id).ShouldBeNull();
	}

	[Theory]
	[InlineData(0L)]
	[InlineData(-1L)]
	[InlineData(long.MinValue)]
	public void GetOrDefault_with_non_positive_id_returns_null(long id)
	{
		Seed();

		CreateRepository().GetOrDefault(id).ShouldBeNull();
	}

	[Fact]
	public void Get_when_entity_is_active_returns_it()
	{
		var seeded = Seed("active");

		CreateRepository().Get(seeded.Id).Id.ShouldBe(seeded.Id);
	}

	[Fact]
	public void Get_when_id_does_not_exist_throws_not_found() =>
		Should.Throw<LSCoreNotFoundException>(() => CreateRepository().Get(9999));

	[Fact]
	public void Get_when_entity_is_soft_deleted_throws_not_found()
	{
		var seeded = Seed(isActive: false);

		Should.Throw<LSCoreNotFoundException>(() => CreateRepository().Get(seeded.Id));
	}

	[Theory]
	[InlineData(0L)]
	[InlineData(-5L)]
	public void Get_with_non_positive_id_throws_not_found(long id) =>
		Should.Throw<LSCoreNotFoundException>(() => CreateRepository().Get(id));

	[Fact]
	public void GetMultiple_returns_only_active_entities()
	{
		Seed("first");
		Seed("second");
		Seed("deleted", isActive: false);

		var results = CreateRepository().GetMultiple().ToList();

		results.Select(x => x.Name).ShouldBe(["first", "second"], ignoreOrder: true);
	}

	[Fact]
	public void GetMultiple_on_empty_set_returns_an_empty_queryable()
	{
		var result = CreateRepository().GetMultiple();

		result.ShouldNotBeNull();
		result.ToList().ShouldBeEmpty();
	}

	[Fact]
	public void GetMultiple_returns_an_unexecuted_composable_queryable()
	{
		Seed("alpha", rank: 1);
		Seed("beta", rank: 2);
		Seed("alpha", rank: 3, isActive: false);

		var composed = CreateRepository().GetMultiple().Where(x => x.Name == "alpha");

		// ToQueryString only works on a queryable EF has not executed, and its output proves the
		// IsActive filter and the caller's predicate were both pushed into one SQL statement.
		var sql = composed.ToQueryString();
		sql.ShouldContain("IsActive");
		sql.ShouldContain("Name");

		composed.ToList().Single().Rank.ShouldBe(1);
	}

	[Fact]
	public void GetMultiple_composes_with_server_side_ordering_and_paging()
	{
		Seed("a", rank: 3);
		Seed("b", rank: 1);
		Seed("c", rank: 2);

		var page = CreateRepository()
			.GetMultiple()
			.OrderBy(x => x.Rank)
			.Skip(1)
			.Take(1)
			.Select(x => x.Name)
			.ToList();

		page.ShouldBe(["c"]);
	}

	[Fact]
	public void GetMultiple_reflects_rows_soft_deleted_after_the_queryable_was_built()
	{
		var seeded = Seed("target");
		var repository = CreateRepository();
		var queryable = repository.GetMultiple();

		repository.SoftDelete(seeded);

		// Deferred execution: the query runs at ToList, not at GetMultiple, so it sees the delete.
		queryable.ToList().ShouldBeEmpty();
	}

	[Fact]
	public void Repository_over_a_second_entity_type_reads_its_own_table()
	{
		Context
			.Set<RelatedTestEntity>()
			.Add(new RelatedTestEntity { Note = "note", IsActive = true });
		Context.SaveChanges();

		var repository = new LSCoreRepositoryBase<RelatedTestEntity>(Context, timeProvider: Clock);

		repository.GetMultiple().Single().Note.ShouldBe("note");
	}
}
