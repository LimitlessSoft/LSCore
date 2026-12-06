using LSCore.Exceptions;
using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class RepositorySoftDeleteTests : RepositoryTestBase
{
	[Fact]
	public void SoftDelete_entity_clears_IsActive_and_stamps_the_update_audit_fields()
	{
		var seeded = Seed();

		CreateRepository(currentUserId: 42).SoftDelete(seeded);

		seeded.IsActive.ShouldBeFalse();
		seeded.UpdatedAt.ShouldBe(Now);
		seeded.UpdatedBy.ShouldBe(42);
	}

	[Fact]
	public void SoftDelete_entity_calls_SaveChanges_once()
	{
		var seeded = Seed();
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).SoftDelete(seeded);

		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void SoftDelete_entity_loaded_by_another_context_is_persisted()
	{
		var seeded = Seed();
		using var other = NewContext();
		var detached = other.Set<TestEntity>().AsNoTracking().Single(x => x.Id == seeded.Id);
		using var context = NewContext();

		CreateRepository(context, currentUserId: 42).SoftDelete(detached);

		using var verification = NewContext();
		var row = verification.Set<TestEntity>().Single(x => x.Id == seeded.Id);
		row.IsActive.ShouldBeFalse();
		row.UpdatedAt.ShouldBe(Now);
		row.UpdatedBy.ShouldBe(42);
		row.Name.ShouldBe(seeded.Name);
	}

	[Fact]
	public void SoftDelete_hides_the_row_from_reads_but_leaves_it_in_the_table()
	{
		var seeded = Seed();
		var repository = CreateRepository();

		repository.SoftDelete(seeded);

		repository.GetOrDefault(seeded.Id).ShouldBeNull();
		Should.Throw<LSCoreNotFoundException>(() => repository.Get(seeded.Id));
		repository.GetMultiple().ShouldBeEmpty();

		using var verification = NewContext();
		verification.Set<TestEntity>().Count().ShouldBe(1);
		verification.Set<TestEntity>().Single().IsActive.ShouldBeFalse();
	}

	[Fact]
	public void SoftDelete_entity_that_is_already_inactive_is_a_no_op()
	{
		var seeded = Seed(isActive: false);
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording, currentUserId: 42).SoftDelete(seeded);

		// The batch overload filters on IsActive and bails out before saving, so a redundant
		// delete neither re-stamps the audit fields nor hits the database.
		seeded.UpdatedAt.ShouldBeNull();
		seeded.UpdatedBy.ShouldBeNull();
		recording.SaveChangesCallCount.ShouldBe(0);
	}

	[Fact]
	public void SoftDelete_by_id_for_a_missing_id_throws_not_found() =>
		Should.Throw<LSCoreNotFoundException>(() => CreateRepository().SoftDelete(9999));

	[Fact]
	public void SoftDelete_by_id_deletes_the_row()
	{
		var seeded = Seed();

		CreateRepository(currentUserId: 42).SoftDelete(seeded.Id);

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().IsActive.ShouldBeFalse();
		verification.Set<TestEntity>().Single().UpdatedBy.ShouldBe(42);
	}

	[Fact]
	public void SoftDelete_by_id_on_an_already_soft_deleted_row_is_idempotent()
	{
		var seeded = Seed();
		var repository = CreateRepository();
		repository.SoftDelete(seeded.Id);
		var firstUpdatedAt = seeded.UpdatedAt;

		Clock.Advance(TimeSpan.FromHours(1));
		Should.NotThrow(() => repository.SoftDelete(seeded.Id));

		// The id lookup deliberately ignores IsActive, so a second delete finds the row and then
		// does nothing to it -- neither a not-found exception nor a refreshed UpdatedAt.
		seeded.UpdatedAt.ShouldBe(firstUpdatedAt);
	}

	[Fact]
	public void SoftDelete_by_ids_for_a_missing_id_throws_not_found_and_deletes_nothing()
	{
		var seeded = Seed();

		Should.Throw<LSCoreNotFoundException>(() =>
			CreateRepository().SoftDelete([seeded.Id, 9999])
		);

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().IsActive.ShouldBeTrue();
	}

	[Fact]
	public void SoftDelete_by_ids_deletes_every_requested_row()
	{
		var first = Seed("a");
		var second = Seed("b");
		Seed("c");

		CreateRepository().SoftDelete([first.Id, second.Id]);

		using var verification = NewContext();
		verification.Set<TestEntity>().Count(x => x.IsActive).ShouldBe(1);
	}

	[Fact]
	public void SoftDelete_by_ids_with_an_empty_list_does_not_call_SaveChanges()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).SoftDelete(Array.Empty<long>());

		// Nothing to load and nothing active to stamp, so both short-circuits fire and the
		// context is never asked to save.
		recording.SaveChangesCallCount.ShouldBe(0);
	}

	[Fact]
	public void SoftDelete_by_ids_deduplicates_before_the_existence_check()
	{
		var seeded = Seed();

		Should.NotThrow(() => CreateRepository().SoftDelete([seeded.Id, seeded.Id, seeded.Id]));

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().IsActive.ShouldBeFalse();
	}

	[Fact]
	public void SoftDelete_by_ids_mixing_active_and_inactive_rows_only_stamps_the_active_ones()
	{
		var active = Seed("active");
		var inactive = Seed("inactive", isActive: false);

		CreateRepository(currentUserId: 42).SoftDelete([active.Id, inactive.Id]);

		using var verification = NewContext();
		var rows = verification.Set<TestEntity>().OrderBy(x => x.Id).ToList();
		rows.ShouldAllBe(x => !x.IsActive);
		rows[0].UpdatedBy.ShouldBe(42);
		rows[1].UpdatedBy.ShouldBeNull();
	}

	[Fact]
	public void SoftDelete_by_ids_materialises_the_rows_before_mutating_them()
	{
		var entities = Enumerable.Range(0, 5).Select(i => Seed($"e{i}")).ToList();

		// The rows are loaded into a list first, so flipping IsActive while walking them cannot
		// interfere with the query that produced them.
		Should.NotThrow(() => CreateRepository().SoftDelete(entities.Select(x => x.Id).ToList()));

		using var verification = NewContext();
		verification.Set<TestEntity>().Count(x => x.IsActive).ShouldBe(0);
	}

	[Fact]
	public void SoftDelete_entities_with_an_empty_collection_does_not_call_SaveChanges()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).SoftDelete(Array.Empty<TestEntity>());

		recording.SaveChangesCallCount.ShouldBe(0);
	}

	[Fact]
	public void SoftDelete_entities_stamps_the_whole_batch_with_one_timestamp_and_one_save()
	{
		var first = Seed("a");
		var second = Seed("b");
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).SoftDelete([first, second]);

		first.UpdatedAt.ShouldBe(Now);
		second.UpdatedAt.ShouldBe(Now);
		recording.SaveChangesCallCount.ShouldBe(1);
	}

	[Fact]
	public void SoftDelete_entities_enumerates_the_source_sequence_exactly_once()
	{
		var source = new CountingEnumerable<TestEntity>([Seed("a"), Seed("b")]);

		CreateRepository().SoftDelete(source);

		source.EnumerationCount.ShouldBe(1);
	}

	[Fact]
	public void SoftDelete_entities_saves_when_at_least_one_of_them_is_still_active()
	{
		var active = Seed("active");
		var inactive = Seed("inactive", isActive: false);
		var recording = new RecordingDbContext<TestDbContext>(Context);

		CreateRepository(recording).SoftDelete([inactive, active]);

		recording.SaveChangesCallCount.ShouldBe(1);
		active.IsActive.ShouldBeFalse();
		inactive.UpdatedAt.ShouldBeNull();
	}
}
