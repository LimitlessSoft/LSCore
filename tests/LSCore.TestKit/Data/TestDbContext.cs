using LSCore.Repository;
using Microsoft.EntityFrameworkCore;

namespace LSCore.TestKit.Data;

/// <summary>
/// An <see cref="LSCoreDbContext{TContext}"/> over the TestKit entities. It deliberately declares
/// no <c>DbSet</c> properties: entities are discovered through <c>OnModelCreating</c> only, which
/// is the shape LSCore's <c>ILSCoreDbContext.Set&lt;T&gt;()</c> abstraction assumes.
/// </summary>
public class TestDbContext(DbContextOptions<TestDbContext> options)
	: LSCoreDbContext<TestDbContext>(options)
{
	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		modelBuilder.Entity<TestEntity>().AddMap(new TestEntityMap());
		modelBuilder.Entity<RelatedTestEntity>().AddMap(new RelatedTestEntityMap());
	}
}
