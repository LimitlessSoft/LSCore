using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class RepositoryUpdateTests : RepositoryTestBase
{
	[Fact]
	public void Update_stamps_UpdatedAt_from_the_time_provider()
	{
		var seeded = Seed();

		CreateRepository().Update(seeded);

		seeded.UpdatedAt.ShouldBe(Now);
		seeded.UpdatedAt!.Value.Kind.ShouldBe(DateTimeKind.Utc);
	}

	[Fact]
	public void Update_without_a_current_user_provider_leaves_UpdatedBy_null()
	{
		var seeded = Seed();

		CreateRepository().Update(seeded);

		seeded.UpdatedBy.ShouldBeNull();
	}

	[Fact]
	public void Update_with_a_current_user_provider_stamps_UpdatedBy()
	{
		var seeded = Seed();

		CreateRepository(currentUserId: 42).Update(seeded);

		seeded.UpdatedBy.ShouldBe(42);
	}

	[Fact]
	public void Update_overwrites_a_caller_supplied_UpdatedBy_with_the_current_user()
	{
		var seeded = Seed();
		seeded.UpdatedBy = 7;

		CreateRepository(currentUserId: 42).Update(seeded);

		// Unlike CreatedBy, UpdatedBy always describes the write happening now, so a caller value
		// is not preserved.
		seeded.UpdatedBy.ShouldBe(42);
	}

	[Fact]
	public void Update_leaves_the_creation_audit_fields_alone()
	{
		var createdAt = new DateTime(2020, 5, 6, 7, 8, 9, DateTimeKind.Utc);
		var seeded = Seed(createdBy: 11, createdAt: createdAt);

		CreateRepository(currentUserId: 42).Update(seeded);

		using var verification = NewContext();
		var stored = verification.Set<TestEntity>().Single();
		stored.CreatedBy.ShouldBe(11);
		stored.CreatedAt.ShouldBe(createdAt);
	}

	[Fact]
	public void Update_persists_the_changed_columns()
	{
		var seeded = Seed("before", rank: 1);
		seeded.Name = "after";
		seeded.Rank = 9;

		CreateRepository().Update(seeded);

		using var verification = NewContext();
		var stored = verification.Set<TestEntity>().Single();
		stored.Name.ShouldBe("after");
		stored.Rank.ShouldBe(9);
	}

	[Fact]
	public void Update_marks_every_property_modified_not_only_the_changed_ones()
	{
		var seeded = Seed("before");
		seeded.Name = "after";

		var recording = new RecordingDbContext<TestDbContext>(Context);
		List<string> modified = [];
		recording.BeforeSaveChanges = context =>
			modified.AddRange(
				context
					.Entry(seeded)
					.Properties.Where(p => p.IsModified)
					.Select(p => p.Metadata.Name)
			);

		CreateRepository(recording).Update(seeded);

		// UpdateRange puts the entity into the Modified state wholesale, so every mapped column is
		// written back -- including ones the caller never touched.
		modified.ShouldBe(
			["CreatedAt", "CreatedBy", "IsActive", "Name", "Rank", "UpdatedAt", "UpdatedBy"],
			ignoreOrder: true
		);
	}

	[Fact]
	public void Update_with_a_detached_entity_attaches_and_saves_it()
	{
		var seeded = Seed("before", createdBy: 3);

		using var context = NewContext();
		var detached = new TestEntity
		{
			Id = seeded.Id,
			Name = "after",
			IsActive = true,
			CreatedAt = seeded.CreatedAt,
			CreatedBy = seeded.CreatedBy,
		};

		new LSCoreRepositoryBase<TestEntity>(context, timeProvider: Clock).Update(detached);

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().Name.ShouldBe("after");
	}

	[Fact]
	public void Update_with_a_detached_entity_wipes_columns_the_caller_did_not_populate()
	{
		var seeded = Seed("before", createdBy: 3, createdAt: new DateTime(2020, 1, 1));

		using var context = NewContext();
		var partiallyPopulated = new TestEntity
		{
			Id = seeded.Id,
			Name = "after",
			IsActive = true,
		};

		new LSCoreRepositoryBase<TestEntity>(context, timeProvider: Clock).Update(
			partiallyPopulated
		);

		using var verification = NewContext();
		var stored = verification.Set<TestEntity>().Single();

		// A wart worth pinning: because UpdateRange writes every column, round-tripping a partial
		// DTO through Update silently destroys CreatedAt/CreatedBy rather than leaving them.
		stored.CreatedBy.ShouldBe(0);
		stored.CreatedAt.ShouldBe(default(DateTime));
	}

	[Fact]
	public void Update_on_a_soft_deleted_entity_succeeds_because_it_does_not_filter_on_IsActive()
	{
		var seeded = Seed("before", isActive: false);
		seeded.Name = "after";

		CreateRepository().Update(seeded);

		using var verification = NewContext();
		var stored = verification.Set<TestEntity>().Single();
		stored.Name.ShouldBe("after");
		stored.IsActive.ShouldBeFalse();
	}

	[Fact]
	public void Update_with_an_empty_collection_still_calls_SaveChanges()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).Update([]);

		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void Update_batch_calls_SaveChanges_once()
	{
		var first = Seed("a");
		var second = Seed("b");
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).Update([first, second]);

		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void Update_enumerates_the_source_sequence_exactly_once()
	{
		var source = new CountingEnumerable<TestEntity>([Seed("a"), Seed("b")]);

		CreateRepository().Update(source);

		source.EnumerationCount.ShouldBe(1);
	}

	[Fact]
	public void Update_stamps_every_entity_in_the_batch_with_the_same_timestamp()
	{
		var first = Seed("a");
		var second = Seed("b");

		CreateRepository().Update([first, second]);

		first.UpdatedAt.ShouldBe(Now);
		second.UpdatedAt.ShouldBe(first.UpdatedAt);
	}

	[Fact]
	public void Update_for_an_id_that_does_not_exist_throws_a_concurrency_exception()
	{
		using var context = NewContext();
		var repository = new LSCoreRepositoryBase<TestEntity>(context, timeProvider: Clock);

		Should.Throw<DbUpdateConcurrencyException>(() =>
			repository.Update(
				new TestEntity
				{
					Id = 777,
					Name = "ghost",
					IsActive = true,
				}
			)
		);
	}
}
