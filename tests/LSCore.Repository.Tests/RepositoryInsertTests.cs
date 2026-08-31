using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class RepositoryInsertTests : RepositoryTestBase
{
	[Fact]
	public void Insert_stamps_CreatedAt_from_the_time_provider()
	{
		var entity = new TestEntity { Name = "x" };

		CreateRepository().Insert(entity);

		entity.CreatedAt.ShouldBe(Now);
	}

	[Fact]
	public void Insert_stamps_CreatedAt_as_utc_kind()
	{
		var entity = new TestEntity { Name = "x" };

		CreateRepository().Insert(entity);

		entity.CreatedAt.Kind.ShouldBe(DateTimeKind.Utc);
	}

	[Fact]
	public void Insert_overwrites_a_caller_supplied_CreatedAt()
	{
		var entity = new TestEntity { Name = "x", CreatedAt = new DateTime(1999, 1, 1) };

		CreateRepository().Insert(entity);

		entity.CreatedAt.ShouldBe(Now);
	}

	[Fact]
	public void Insert_forces_IsActive_true_over_a_caller_supplied_false()
	{
		var entity = new TestEntity { Name = "x", IsActive = false };

		CreateRepository().Insert(entity);

		entity.IsActive.ShouldBeTrue();
	}

	[Fact]
	public void Insert_without_a_current_user_provider_leaves_CreatedBy_at_the_caller_value()
	{
		var entity = new TestEntity { Name = "x" };

		CreateRepository().Insert(entity);

		entity.CreatedBy.ShouldBe(0);
	}

	[Fact]
	public void Insert_with_a_current_user_provider_stamps_CreatedBy()
	{
		var entity = new TestEntity { Name = "x" };

		CreateRepository(currentUserId: 42).Insert(entity);

		entity.CreatedBy.ShouldBe(42);
	}

	[Fact]
	public void Insert_keeps_a_caller_supplied_CreatedBy_over_the_current_user()
	{
		var entity = new TestEntity { Name = "x", CreatedBy = 7 };

		CreateRepository(currentUserId: 42).Insert(entity);

		entity.CreatedBy.ShouldBe(7);
	}

	[Fact]
	public void Insert_with_a_provider_that_has_no_user_leaves_CreatedBy_alone()
	{
		var entity = new TestEntity { Name = "x" };
		var repository = new LSCoreRepositoryBase<TestEntity>(
			Context,
			new FixedCurrentUserProvider(null),
			Clock
		);

		repository.Insert(entity);

		entity.CreatedBy.ShouldBe(0);
	}

	[Fact]
	public void Insert_does_not_touch_the_update_audit_fields()
	{
		var entity = new TestEntity { Name = "x" };

		CreateRepository(currentUserId: 42).Insert(entity);

		entity.UpdatedAt.ShouldBeNull();
		entity.UpdatedBy.ShouldBeNull();
	}

	[Fact]
	public void Insert_batch_calls_SaveChanges_once_for_the_whole_batch()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);
		var repository = CreateRepository(recording);

		repository.Insert([
			new TestEntity { Name = "a" },
			new TestEntity { Name = "b" },
			new TestEntity { Name = "c" },
		]);

		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void Insert_with_an_empty_collection_still_calls_SaveChanges()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).Insert([]);

		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void Insert_enumerates_the_source_sequence_exactly_once()
	{
		var source = new CountingEnumerable<TestEntity>([
			new TestEntity { Name = "a" },
			new TestEntity { Name = "b" },
		]);

		CreateRepository().Insert(source);

		source.EnumerationCount.ShouldBe(1);
	}

	[Fact]
	public void Insert_batch_assigns_a_generated_key_to_every_entity()
	{
		var entities = new List<TestEntity>
		{
			new() { Name = "a" },
			new() { Name = "b" },
			new() { Name = "c" },
		};

		CreateRepository().Insert(entities);

		entities.ShouldAllBe(x => x.Id > 0);
		entities.Select(x => x.Id).Distinct().Count().ShouldBe(3);
	}

	[Fact]
	public void Insert_persists_the_rows()
	{
		CreateRepository().Insert([new TestEntity { Name = "a" }, new TestEntity { Name = "b" }]);

		using var verification = NewContext();
		verification.Set<TestEntity>().Count().ShouldBe(2);
	}

	[Fact]
	public void Insert_with_a_preset_non_zero_id_keeps_that_id()
	{
		var entity = new TestEntity { Id = 500, Name = "explicit" };

		CreateRepository().Insert(entity);

		entity.Id.ShouldBe(500);

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().Id.ShouldBe(500);
	}

	[Fact]
	public void Insert_with_a_duplicate_key_surfaces_the_provider_error_wrapped_in_DbUpdateException()
	{
		var existing = Seed();

		// A fresh context, so the clash is decided by the database rather than by EF refusing to
		// track two instances of the same key.
		using var context = NewContext();
		var repository = new LSCoreRepositoryBase<TestEntity>(context, timeProvider: Clock);

		// The provider's unique-constraint failure is not rethrown as-is: EF wraps it, so callers
		// have to reach through InnerException to see what the database actually said.
		var exception = Should.Throw<DbUpdateException>(() =>
			repository.Insert(new TestEntity { Id = existing.Id, Name = "duplicate" })
		);

		exception.InnerException.ShouldNotBeNull();
		exception.InnerException.Message.ShouldContain("UNIQUE constraint failed");
	}

	[Fact]
	public void Insert_single_delegates_to_the_batch_overload_and_saves_once()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).Insert(new TestEntity { Name = "a" });

		recording.SaveChangesCallCount.ShouldBe(1);
	}
}
