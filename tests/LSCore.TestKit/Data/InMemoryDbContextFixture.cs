using Microsoft.EntityFrameworkCore;

namespace LSCore.TestKit.Data;

/// <summary>
/// The EF Core in-memory provider, for tests about LINQ filter logic and nothing else. It enforces
/// no constraints and translates nothing, so a test that cares about keys, required columns or
/// SQL translation belongs on <see cref="SqliteDbContextFixture{TContext}"/> instead.
///
/// <para>
/// Each instance gets a database name of its own, so two fixtures alive at the same time cannot
/// see each other's rows.
/// </para>
/// </summary>
public sealed class InMemoryDbContextFixture<TContext> : IDisposable
	where TContext : DbContext
{
	private readonly Func<DbContextOptions<TContext>, TContext> _factory;
	private readonly string _databaseName = $"lscore-tests-{Guid.NewGuid():N}";

	public InMemoryDbContextFixture(Func<DbContextOptions<TContext>, TContext> factory)
	{
		_factory = factory;
		using var context = CreateContext();
		context.Database.EnsureCreated();
	}

	public TContext CreateContext() =>
		_factory(
			new DbContextOptionsBuilder<TContext>()
				.UseInMemoryDatabase(_databaseName)
				.ConfigureWarnings(w =>
					w.Ignore(
						Microsoft
							.EntityFrameworkCore
							.Diagnostics
							.InMemoryEventId
							.TransactionIgnoredWarning
					)
				)
				.Options
		);

	public void Dispose()
	{
		using var context = CreateContext();
		context.Database.EnsureDeleted();
	}
}

/// <summary>
/// <see cref="InMemoryDbContextFixture{TContext}"/> over <see cref="TestDbContext"/>.
/// </summary>
public sealed class InMemoryTestDbContextFixture : IDisposable
{
	private readonly InMemoryDbContextFixture<TestDbContext> _inner = new(
		options => new TestDbContext(options)
	);

	public TestDbContext CreateContext() => _inner.CreateContext();

	public void Dispose() => _inner.Dispose();
}
