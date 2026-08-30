using LSCore.Repository.Contracts;
using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class LSCoreDbContextTests : RepositoryTestBase
{
	[Fact]
	public void LSCoreDbContext_implements_the_abstraction() =>
		Context.ShouldBeAssignableTo<ILSCoreDbContext>();

	[Fact]
	public void Set_returns_a_working_DbSet()
	{
		ILSCoreDbContext context = Context;

		var set = context.Set<TestEntity>();

		set.ShouldNotBeNull();
		set.Add(new TestEntity { Name = "a", IsActive = true });
		context.SaveChanges();
		set.Count().ShouldBe(1);
	}

	[Fact]
	public void Set_resolves_entity_types_that_have_no_DbSet_property()
	{
		// TestDbContext declares no DbSet members at all -- entities exist only because
		// OnModelCreating mapped them, which is the shape ILSCoreDbContext.Set<T>() assumes.
		typeof(TestDbContext)
			.GetProperties()
			.ShouldNotContain(p =>
				p.PropertyType.IsGenericType
				&& p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>)
			);

		ILSCoreDbContext context = Context;

		context.Set<TestEntity>().ShouldNotBeNull();
		context.Set<RelatedTestEntity>().ShouldNotBeNull();
	}

	[Fact]
	public void Set_for_an_unmapped_type_throws()
	{
		ILSCoreDbContext context = Context;

		Should.Throw<InvalidOperationException>(() => context.Set<UnmappedEntity>().ToList());
	}

	[Fact]
	public void SaveChanges_returns_the_number_of_affected_rows()
	{
		ILSCoreDbContext context = Context;
		context
			.Set<TestEntity>()
			.AddRange(
				new TestEntity { Name = "a", IsActive = true },
				new TestEntity { Name = "b", IsActive = true }
			);

		context.SaveChanges().ShouldBe(2);
	}

	[Fact]
	public void SaveChanges_with_nothing_pending_returns_zero() =>
		((ILSCoreDbContext)Context).SaveChanges().ShouldBe(0);

	[Fact]
	public void The_abstraction_can_be_substituted_for_a_pure_unit_test()
	{
		var entities = new List<TestEntity>
		{
			new()
			{
				Id = 1,
				Name = "active",
				IsActive = true,
			},
			new()
			{
				Id = 2,
				Name = "deleted",
				IsActive = false,
			},
		};

		using var inMemory = new InMemoryTestDbContextFixture();
		using var backing = inMemory.CreateContext();
		backing.Set<TestEntity>().AddRange(entities);
		backing.SaveChanges();

		var substitute = Substitute.For<ILSCoreDbContext>();
		substitute.Set<TestEntity>().Returns(backing.Set<TestEntity>());

		var repository = new LSCoreRepositoryBase<TestEntity>(substitute, timeProvider: Clock);

		repository.GetMultiple().Select(x => x.Name).ShouldBe(["active"]);
		substitute.Received().Set<TestEntity>();
		substitute.DidNotReceive().SaveChanges();
	}

	[Fact]
	public void A_write_through_a_substituted_context_still_reports_its_SaveChanges_call()
	{
		using var inMemory = new InMemoryTestDbContextFixture();
		using var backing = inMemory.CreateContext();

		var substitute = Substitute.For<ILSCoreDbContext>();
		substitute.Set<TestEntity>().Returns(backing.Set<TestEntity>());

		new LSCoreRepositoryBase<TestEntity>(substitute, timeProvider: Clock).Insert(
			new TestEntity { Name = "a" }
		);

		// The repository never saves through the real context here, so the row is staged but not
		// persisted -- which is exactly what makes the abstraction unit-testable.
		substitute.Received(1).SaveChanges();
		backing.Set<TestEntity>().ShouldBeEmpty();
	}

	private sealed class UnmappedEntity : LSCoreEntity;
}
