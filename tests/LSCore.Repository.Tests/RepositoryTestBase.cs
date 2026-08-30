using LSCore.Repository.Contracts;
using LSCore.TestKit.Data;
using LSCore.TestKit.Time;
using Microsoft.Extensions.Time.Testing;

namespace LSCore.Repository.Tests;

/// <summary>
/// A private SQLite database and a controllable clock per test. The fixture is created per test
/// rather than shared as a class fixture so that no test can see another's rows.
/// </summary>
public abstract class RepositoryTestBase : IDisposable
{
	private readonly SqliteTestDbContextFixture _fixture = new();

	protected RepositoryTestBase()
	{
		Context = _fixture.CreateContext();
	}

	protected TestDbContext Context { get; }

	protected FakeTimeProvider Clock { get; } = TimeAssertions.Fake();

	protected DateTime Now => Clock.GetUtcNow().UtcDateTime;

	protected TestDbContext NewContext() => _fixture.CreateContext();

	protected LSCoreRepositoryBase<TestEntity> CreateRepository(
		ILSCoreDbContext? dbContext = null,
		long? currentUserId = null
	) =>
		new(
			dbContext ?? Context,
			currentUserId is null ? null : new FixedCurrentUserProvider(currentUserId),
			Clock
		);

	/// <summary>Writes a row straight through EF, bypassing the repository's audit stamping.</summary>
	protected TestEntity Seed(
		string name = "seeded",
		bool isActive = true,
		int? rank = null,
		long createdBy = 0,
		DateTime? createdAt = null
	)
	{
		var entity = new TestEntity
		{
			Name = name,
			Rank = rank,
			IsActive = isActive,
			CreatedBy = createdBy,
			CreatedAt = createdAt ?? new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		};

		Context.Set<TestEntity>().Add(entity);
		Context.SaveChanges();

		return entity;
	}

	public void Dispose()
	{
		Context.Dispose();
		_fixture.Dispose();
		GC.SuppressFinalize(this);
	}
}
