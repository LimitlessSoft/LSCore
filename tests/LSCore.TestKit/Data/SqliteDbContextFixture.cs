using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LSCore.TestKit.Data;

/// <summary>
/// A real relational database for a single test, backed by SQLite in memory.
///
/// <para>
/// Use this for anything that depends on the provider actually being a database: keys, required
/// columns, foreign key constraints, LINQ translation, ordering semantics. Reserve
/// <see cref="InMemoryDbContextFixture{TContext}"/> for pure in-memory filter logic.
/// </para>
///
/// <para>
/// SQLite drops an in-memory database when its last connection closes, so the fixture holds one
/// connection open for its whole lifetime and hands every context that same connection.
/// </para>
/// </summary>
public sealed class SqliteDbContextFixture<TContext> : IDisposable
	where TContext : DbContext
{
	private readonly SqliteConnection _connection;
	private readonly Func<DbContextOptions<TContext>, TContext> _factory;

	public SqliteDbContextFixture(Func<DbContextOptions<TContext>, TContext> factory)
	{
		_factory = factory;
		_connection = new SqliteConnection("DataSource=:memory:");
		_connection.Open();

		using var context = CreateContext();
		context.Database.EnsureCreated();
	}

	/// <summary>
	/// A fresh context over the same database. Take a new one per logical operation when a test
	/// needs to prove something was actually persisted rather than served from the change tracker.
	/// </summary>
	public TContext CreateContext() =>
		_factory(
			new DbContextOptionsBuilder<TContext>()
				.UseSqlite(_connection)
				.EnableSensitiveDataLogging()
				.Options
		);

	public void Dispose() => _connection.Dispose();
}

/// <summary>
/// <see cref="SqliteDbContextFixture{TContext}"/> over <see cref="TestDbContext"/>, usable
/// directly as an xUnit class fixture.
/// </summary>
public sealed class SqliteTestDbContextFixture : IDisposable
{
	private readonly SqliteDbContextFixture<TestDbContext> _inner = new(
		options => new TestDbContext(options)
	);

	public TestDbContext CreateContext() => _inner.CreateContext();

	public void Dispose() => _inner.Dispose();
}
