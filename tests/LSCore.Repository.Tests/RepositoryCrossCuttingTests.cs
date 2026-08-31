using LSCore.Exceptions;
using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

/// <summary>
/// Design-level behaviour that spans every method: the repository owns its own saves and never
/// opens a transaction, so a caller cannot make two repository calls atomic.
/// </summary>
public class RepositoryCrossCuttingTests : RepositoryTestBase
{
	[Fact]
	public void An_insert_stays_committed_when_a_later_call_fails()
	{
		var repository = CreateRepository();
		repository.Insert(new TestEntity { Name = "committed" });

		Should.Throw<DbUpdateConcurrencyException>(() =>
			repository.Update(
				new TestEntity
				{
					Id = 4242,
					Name = "ghost",
					IsActive = true,
				}
			)
		);

		// No ambient transaction is opened anywhere in the repository, so the first write is
		// already durable by the time the second one blows up.
		using var verification = NewContext();
		verification.Set<TestEntity>().Single().Name.ShouldBe("committed");
	}

	[Fact]
	public void A_soft_delete_stays_committed_when_a_later_call_fails()
	{
		var seeded = Seed();
		var repository = CreateRepository();

		repository.SoftDelete(seeded.Id);
		Should.Throw<LSCoreNotFoundException>(() => repository.HardDelete(9999));

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().IsActive.ShouldBeFalse();
	}

	[Fact]
	public void Every_mutating_method_saves_on_its_own()
	{
		var recording = new RecordingDbContext<TestDbContext>(Context);
		var repository = CreateRepository(recording);
		var first = new TestEntity { Name = "a" };
		var second = new TestEntity { Name = "b" };

		repository.Insert(first);
		repository.Insert(second);
		repository.Update(first);
		repository.UpdateOrInsert(second);
		repository.SoftDelete(first);
		repository.HardDelete(second);

		// Six calls, six saves. Batching several repository operations into one unit of work is
		// only possible by going around the repository.
		recording.SaveChangesCallCount.ShouldBe(6);
	}

	[Fact]
	public void Reads_do_not_save()
	{
		Seed();
		var recording = new RecordingDbContext<TestDbContext>(Context);
		var repository = CreateRepository(recording);

		repository.GetMultiple().ToList();
		repository.GetOrDefault(1);
		repository.Get(1);

		recording.SaveChangesCallCount.ShouldBe(0);
	}

	[Fact]
	public void A_caller_supplied_transaction_can_still_wrap_several_repository_calls()
	{
		using var transaction = Context.Database.BeginTransaction();
		var repository = CreateRepository();

		repository.Insert(new TestEntity { Name = "a" });
		repository.Insert(new TestEntity { Name = "b" });
		transaction.Rollback();

		// The repository never opens a transaction of its own, which is what leaves room for the
		// caller to open one -- the only way to make two calls atomic.
		Context.ChangeTracker.Clear();
		Context.Set<TestEntity>().ShouldBeEmpty();
	}

	[Fact]
	public void Two_repositories_over_one_context_write_through_the_same_change_tracker()
	{
		var testEntities = CreateRepository();
		var related = new LSCoreRepositoryBase<RelatedTestEntity>(Context, timeProvider: Clock);
		var pending = new TestEntity { Name = "pending", IsActive = true };
		Context.Set<TestEntity>().Add(pending);

		// The second repository's save flushes the first repository's -- and the caller's --
		// pending work too, because they all share one context.
		related.Insert(new RelatedTestEntity { Note = "n" });

		using var verification = NewContext();
		verification.Set<TestEntity>().Single().Name.ShouldBe("pending");
		verification.Set<RelatedTestEntity>().Count().ShouldBe(1);
		testEntities.GetMultiple().Count().ShouldBe(1);
	}

	[Fact]
	public void The_audit_timestamp_is_always_utc_across_every_write()
	{
		var repository = CreateRepository(currentUserId: 42);
		var entity = new TestEntity { Name = "a" };

		repository.Insert(entity);
		entity.CreatedAt.Kind.ShouldBe(DateTimeKind.Utc);

		repository.Update(entity);
		entity.UpdatedAt!.Value.Kind.ShouldBe(DateTimeKind.Utc);

		Clock.Advance(TimeSpan.FromMinutes(1));
		repository.SoftDelete(entity);
		entity.UpdatedAt!.Value.Kind.ShouldBe(DateTimeKind.Utc);
		entity.UpdatedAt.ShouldBe(Now);
	}
}
