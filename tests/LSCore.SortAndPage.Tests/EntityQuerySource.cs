using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;

namespace LSCore.SortAndPage.Tests;

/// <summary>
/// Hands a test an <see cref="IQueryable{T}"/> over a known set of rows, so the same test body
/// can be run once against LINQ-to-Objects and once against a real EF provider. Sorting and
/// paging are expression trees; translation is where they break, and only the provider knows.
/// </summary>
public abstract class EntityQuerySource : IDisposable
{
	public abstract IQueryable<TestEntity> Seed(IEnumerable<TestEntity> rows);

	public virtual void Dispose() { }
}

/// <summary>
/// LINQ-to-Objects: the queryable a unit test would naively reach for.
/// </summary>
public sealed class ObjectsQuerySource : EntityQuerySource
{
	public override IQueryable<TestEntity> Seed(IEnumerable<TestEntity> rows) =>
		rows.ToList().AsQueryable();
}

/// <summary>
/// A real relational provider on SQLite, over the TestKit fixture. The context handing out the
/// queryable stays alive until the source is disposed, since the query is enumerated lazily.
/// </summary>
public sealed class SqliteQuerySource : EntityQuerySource
{
	private readonly SqliteTestDbContextFixture _fixture = new();
	private TestDbContext? _context;

	public override IQueryable<TestEntity> Seed(IEnumerable<TestEntity> rows)
	{
		using (var seedContext = _fixture.CreateContext())
		{
			seedContext.AddRange(rows);
			seedContext.SaveChanges();
		}

		_context?.Dispose();
		_context = _fixture.CreateContext();

		return _context.Set<TestEntity>();
	}

	public override void Dispose()
	{
		_context?.Dispose();
		_fixture.Dispose();
	}
}
