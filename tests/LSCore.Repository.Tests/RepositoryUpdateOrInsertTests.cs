using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class RepositoryUpdateOrInsertTests : RepositoryTestBase
{
	[Fact]
	public void UpdateOrInsert_with_id_zero_takes_the_insert_path()
	{
		var entity = new TestEntity { Name = "new", IsActive = false };

		CreateRepository(currentUserId: 42).UpdateOrInsert(entity);

		entity.Id.ShouldBeGreaterThan(0);
		entity.CreatedAt.ShouldBe(Now);
		entity.CreatedBy.ShouldBe(42);
		entity.IsActive.ShouldBeTrue();
		entity.UpdatedAt.ShouldBeNull();
	}

	[Fact]
	public void UpdateOrInsert_with_an_existing_id_takes_the_update_path()
	{
		var seeded = Seed("before");
		seeded.Name = "after";

		CreateRepository(currentUserId: 42).UpdateOrInsert(seeded);

		seeded.UpdatedAt.ShouldBe(Now);
		seeded.UpdatedBy.ShouldBe(42);

		using var verification = NewContext();
		verification.Set<TestEntity>().Count().ShouldBe(1);
		verification.Set<TestEntity>().Single().Name.ShouldBe("after");
	}

	[Fact]
	public void UpdateOrInsert_with_a_positive_id_that_does_not_exist_throws_a_concurrency_exception()
	{
		using var context = NewContext();
		var repository = new LSCoreRepositoryBase<TestEntity>(context, timeProvider: Clock);

		Should.Throw<DbUpdateConcurrencyException>(() =>
			repository.UpdateOrInsert(
				new TestEntity
				{
					Id = 12345,
					Name = "ghost",
					IsActive = true,
				}
			)
		);
	}

	[Fact]
	public void UpdateOrInsert_with_a_negative_id_takes_the_update_path_and_throws()
	{
		using var context = NewContext();
		var repository = new LSCoreRepositoryBase<TestEntity>(context, timeProvider: Clock);

		// Only `Id == 0` is treated as "new", so a negative id -- which no generated key ever has
		// -- is routed to Update and fails on a row that was never there.
		Should.Throw<DbUpdateConcurrencyException>(() =>
			repository.UpdateOrInsert(
				new TestEntity
				{
					Id = -1,
					Name = "negative",
					IsActive = true,
				}
			)
		);
	}

	[Fact]
	public void UpdateOrInsert_with_a_negative_id_that_exists_updates_it()
	{
		var seeded = new TestEntity
		{
			Id = -10,
			Name = "before",
			IsActive = true,
			CreatedAt = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		};
		Context.Set<TestEntity>().Add(seeded);
		Context.SaveChanges();

		seeded.Name = "after";
		CreateRepository().UpdateOrInsert(seeded);

		using var verification = NewContext();
		verification.Set<TestEntity>().Single(x => x.Id == -10).Name.ShouldBe("after");
	}

	[Fact]
	public void UpdateOrInsert_insert_path_does_not_reuse_a_previously_soft_deleted_row()
	{
		Seed(isActive: false);

		CreateRepository().UpdateOrInsert(new TestEntity { Name = "new" });

		using var verification = NewContext();
		verification.Set<TestEntity>().Count().ShouldBe(2);
	}
}
