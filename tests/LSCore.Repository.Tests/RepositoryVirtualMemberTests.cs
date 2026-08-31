using LSCore.Repository.Contracts;
using LSCore.TestKit.Data;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

/// <summary>
/// Every repository member is virtual, and the single-entity overloads are implemented in terms of
/// the batch ones. These pin that delegation, because subclasses rely on it: overriding the batch
/// method is enough to change the single one.
/// </summary>
public class RepositoryVirtualMemberTests : RepositoryTestBase
{
	private sealed class SpyRepository(
		ILSCoreDbContext dbContext,
		ILSCoreCurrentUserProvider? currentUserProvider = null,
		TimeProvider? timeProvider = null
	) : LSCoreRepositoryBase<TestEntity>(dbContext, currentUserProvider, timeProvider)
	{
		public List<string> Calls { get; } = [];
		public TestEntity? GetOrDefaultResult { get; set; }
		public bool StubGetOrDefault { get; set; }

		public override TestEntity? GetOrDefault(long id)
		{
			Calls.Add(nameof(GetOrDefault));
			return StubGetOrDefault ? GetOrDefaultResult : base.GetOrDefault(id);
		}

		public override void Insert(IEnumerable<TestEntity> entities)
		{
			Calls.Add(nameof(Insert));
			base.Insert(entities);
		}

		public override void Update(IEnumerable<TestEntity> entities)
		{
			Calls.Add(nameof(Update));
			base.Update(entities);
		}

		public override void SoftDelete(IEnumerable<TestEntity> entities)
		{
			Calls.Add("SoftDeleteEntities");
			base.SoftDelete(entities);
		}

		public override void SoftDelete(IEnumerable<long> ids)
		{
			Calls.Add("SoftDeleteIds");
			base.SoftDelete(ids);
		}

		public override void HardDelete(IEnumerable<TestEntity> entities)
		{
			Calls.Add("HardDeleteEntities");
			base.HardDelete(entities);
		}

		public override void HardDelete(IEnumerable<long> ids)
		{
			Calls.Add("HardDeleteIds");
			base.HardDelete(ids);
		}
	}

	private sealed class FixedClockRepository(ILSCoreDbContext dbContext, DateTime utcNow)
		: LSCoreRepositoryBase<TestEntity>(dbContext)
	{
		protected override DateTime UtcNow => utcNow;
		protected override long? CurrentUserId => 99;
	}

	private SpyRepository CreateSpy() => new(Context, timeProvider: Clock);

	[Fact]
	public void Get_delegates_to_the_overridden_GetOrDefault()
	{
		var substitute = new TestEntity { Id = 123, Name = "from override" };
		var repository = CreateSpy();
		repository.StubGetOrDefault = true;
		repository.GetOrDefaultResult = substitute;

		repository.Get(1).ShouldBeSameAs(substitute);
		repository.Calls.ShouldBe([nameof(LSCoreRepositoryBase<TestEntity>.GetOrDefault)]);
	}

	[Fact]
	public void Insert_single_delegates_to_the_overridden_batch_overload()
	{
		var repository = CreateSpy();

		repository.Insert(new TestEntity { Name = "a" });

		repository.Calls.ShouldBe(["Insert"]);
	}

	[Fact]
	public void Update_single_delegates_to_the_overridden_batch_overload()
	{
		var repository = CreateSpy();

		repository.Update(Seed());

		repository.Calls.ShouldBe(["Update"]);
	}

	[Fact]
	public void SoftDelete_single_entity_delegates_to_the_overridden_batch_overload()
	{
		var repository = CreateSpy();

		repository.SoftDelete(Seed());

		repository.Calls.ShouldBe(["SoftDeleteEntities"]);
	}

	[Fact]
	public void SoftDelete_by_id_delegates_through_both_overridden_batch_overloads()
	{
		var repository = CreateSpy();

		repository.SoftDelete(Seed().Id);

		repository.Calls.ShouldBe(["SoftDeleteIds", "SoftDeleteEntities"]);
	}

	[Fact]
	public void HardDelete_single_entity_delegates_to_the_overridden_batch_overload()
	{
		var repository = CreateSpy();

		repository.HardDelete(Seed());

		repository.Calls.ShouldBe(["HardDeleteEntities"]);
	}

	[Fact]
	public void HardDelete_by_id_delegates_through_both_overridden_batch_overloads()
	{
		var repository = CreateSpy();

		repository.HardDelete(Seed().Id);

		repository.Calls.ShouldBe(["HardDeleteIds", "HardDeleteEntities"]);
	}

	[Fact]
	public void UtcNow_and_CurrentUserId_are_overridable_without_a_provider_or_clock()
	{
		var frozen = new DateTime(2031, 7, 8, 9, 10, 11, DateTimeKind.Utc);
		var entity = new TestEntity { Name = "a" };

		new FixedClockRepository(Context, frozen).Insert(entity);

		entity.CreatedAt.ShouldBe(frozen);
		entity.CreatedBy.ShouldBe(99);
	}

	[Fact]
	public void Constructor_defaults_to_the_system_clock_when_no_time_provider_is_given()
	{
		var entity = new TestEntity { Name = "a" };
		var before = DateTime.UtcNow;

		new LSCoreRepositoryBase<TestEntity>(Context).Insert(entity);

		entity.CreatedAt.ShouldBeGreaterThanOrEqualTo(before.AddSeconds(-1));
		entity.CreatedAt.ShouldBeLessThanOrEqualTo(DateTime.UtcNow.AddSeconds(1));
	}

	[Fact]
	public void The_current_user_provider_is_consulted_per_call_not_captured_once()
	{
		var provider = new MutableCurrentUserProvider { CurrentUserId = 1 };
		var repository = new LSCoreRepositoryBase<TestEntity>(Context, provider, Clock);
		var first = new TestEntity { Name = "a" };
		repository.Insert(first);

		provider.CurrentUserId = 2;
		var second = new TestEntity { Name = "b" };
		repository.Insert(second);

		first.CreatedBy.ShouldBe(1);
		second.CreatedBy.ShouldBe(2);
	}

	[Fact]
	public void The_time_provider_is_read_per_call()
	{
		var repository = CreateRepository();
		var first = new TestEntity { Name = "a" };
		repository.Insert(first);

		Clock.Advance(TimeSpan.FromMinutes(5));
		var second = new TestEntity { Name = "b" };
		repository.Insert(second);

		second.CreatedAt.ShouldBe(first.CreatedAt.AddMinutes(5));
	}

	private sealed class MutableCurrentUserProvider : ILSCoreCurrentUserProvider
	{
		public long? CurrentUserId { get; set; }
	}
}
