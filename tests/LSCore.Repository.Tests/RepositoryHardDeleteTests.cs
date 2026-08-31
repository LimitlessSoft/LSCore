using LSCore.Exceptions;
using LSCore.TestKit.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class RepositoryHardDeleteTests : RepositoryTestBase
{
	[Fact]
	public void HardDelete_entity_removes_the_row()
	{
		var seeded = Seed();

		CreateRepository().HardDelete(seeded);

		using var verification = NewContext();
		verification.Set<TestEntity>().ShouldBeEmpty();
	}

	[Fact]
	public void HardDelete_entity_calls_SaveChanges_once()
	{
		var seeded = Seed();
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).HardDelete(seeded);

		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void HardDelete_by_id_for_a_missing_id_throws_not_found() =>
		Should.Throw<LSCoreNotFoundException>(() => CreateRepository().HardDelete(9999));

	[Fact]
	public void HardDelete_by_id_removes_the_row()
	{
		var seeded = Seed();

		CreateRepository().HardDelete(seeded.Id);

		using var verification = NewContext();
		verification.Set<TestEntity>().ShouldBeEmpty();
	}

	[Fact]
	public void HardDelete_by_id_can_purge_a_soft_deleted_row()
	{
		var seeded = Seed(isActive: false);

		// The id lookup for deletes deliberately ignores IsActive, so soft-deleting a row does not
		// make it unpurgeable -- which it would be if the lookup went through Get.
		CreateRepository().HardDelete(seeded.Id);

		using var verification = NewContext();
		verification.Set<TestEntity>().ShouldBeEmpty();
	}

	[Fact]
	public void HardDelete_by_ids_can_purge_soft_deleted_rows()
	{
		var active = Seed("active");
		var inactive = Seed("inactive", isActive: false);

		CreateRepository().HardDelete([active.Id, inactive.Id]);

		using var verification = NewContext();
		verification.Set<TestEntity>().ShouldBeEmpty();
	}

	[Fact]
	public void HardDelete_by_ids_for_a_missing_id_throws_not_found_and_deletes_nothing()
	{
		var seeded = Seed();

		Should.Throw<LSCoreNotFoundException>(() =>
			CreateRepository().HardDelete([seeded.Id, 9999])
		);

		using var verification = NewContext();
		verification.Set<TestEntity>().Count().ShouldBe(1);
	}

	[Fact]
	public void HardDelete_by_ids_with_an_empty_list_still_calls_SaveChanges()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).HardDelete(Array.Empty<long>());

		// RemoveRange over nothing, then an unconditional save -- unlike the soft delete path,
		// which short-circuits before saving.
		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void HardDelete_entities_with_an_empty_collection_still_calls_SaveChanges()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).HardDelete(Array.Empty<TestEntity>());

		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void HardDelete_by_ids_deduplicates_before_the_existence_check()
	{
		var seeded = Seed();

		Should.NotThrow(() => CreateRepository().HardDelete([seeded.Id, seeded.Id]));

		using var verification = NewContext();
		verification.Set<TestEntity>().ShouldBeEmpty();
	}

	[Fact]
	public void HardDelete_entities_removes_the_whole_batch_in_one_save()
	{
		var first = Seed("a");
		var second = Seed("b");
		Seed("c");
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).HardDelete([first, second]);

		recording.SaveChangesCallCount.ShouldBe(1);

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().Name.ShouldBe("c");
	}

	[Fact]
	public void HardDelete_with_dependent_rows_surfaces_the_provider_constraint_error()
	{
		using var fixture = new SqliteDbContextFixture<FkDbContext>(options => new FkDbContext(
			options
		));

		long parentId;
		using (var seeding = fixture.CreateContext())
		{
			var parent = new FkParent { Name = "parent", IsActive = true };
			seeding.Set<FkParent>().Add(parent);
			seeding.SaveChanges();
			seeding.Set<FkChild>().Add(new FkChild { FkParentId = parent.Id, IsActive = true });
			seeding.SaveChanges();
			parentId = parent.Id;
		}

		// A fresh context, so the dependent row is not tracked and the restriction is enforced by
		// the database rather than by EF's own fixup.
		using var context = fixture.CreateContext();
		context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = ON;");

		var repository = new LSCoreRepositoryBase<FkParent>(context, timeProvider: Clock);

		var exception = Should.Throw<DbUpdateException>(() => repository.HardDelete(parentId));

		exception.InnerException.ShouldBeOfType<SqliteException>();
	}
}
