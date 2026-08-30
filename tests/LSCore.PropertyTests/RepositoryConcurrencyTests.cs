using LSCore.Repository;
using LSCore.TestKit.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// What two writers of the same row get from <c>LSCoreRepositoryBase</c>.
///
/// <para>
/// <c>LSCoreEntity</c> carries <c>Id</c>, <c>IsActive</c> and four audit columns, and no
/// concurrency token -- no <c>rowversion</c>, no <c>[ConcurrencyCheck]</c>. <c>Update</c> calls
/// <c>UpdateRange</c>, which marks every scalar property modified, so the generated statement sets
/// all of them with no <c>WHERE</c> clause beyond the key. Both facts together are the behaviour
/// these tests document: writes never conflict, and the last one to commit wins outright.
/// </para>
///
/// <para>
/// The database is a temporary file rather than the shared in-memory connection
/// <see cref="SqliteTestDbContextFixture"/> hands out, because that fixture gives every context
/// the same <c>SqliteConnection</c> and a connection is not thread-safe. Each writer here opens its
/// own.
/// </para>
/// </summary>
public sealed class RepositoryConcurrencyTests : IDisposable
{
	private const int Writers = 8;

	private readonly string _databasePath = Path.Combine(
		Path.GetTempPath(),
		$"lscore-repository-concurrency-{Guid.NewGuid():N}.db"
	);

	public RepositoryConcurrencyTests()
	{
		using var context = CreateContext();
		context.Database.EnsureCreated();
		// One writer at a time either way, but with a write-ahead log a blocked writer waits for
		// the lock instead of failing the statement outright.
		context.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL;");
	}

	/// <summary>
	/// Every writer commits and none of them sees a conflict: there is nothing in the model for
	/// EF Core to check a row version against, so no write is ever rejected.
	/// </summary>
	[Fact]
	public async Task Concurrent_updates_to_one_row_all_commit_without_a_conflict()
	{
		var id = Insert("original");

		await Task.WhenAll(
			Enumerable
				.Range(0, Writers)
				.Select(writer =>
					Task.Run(() =>
					{
						using var context = CreateContext();
						var repository = new LSCoreRepositoryBase<TestEntity>(context);
						var entity = repository.Get(id);
						entity.Name = $"writer-{writer}";
						repository.Update(entity);
					})
				)
		);

		var names = Enumerable.Range(0, Writers).Select(i => $"writer-{i}");
		Read(id).Name.ShouldBeOneOf([.. names]);
	}

	/// <summary>
	/// The lost update, spelled out. Two writers read the same row, each changes a different
	/// column, and the second commit silently discards the first writer's change -- it writes back
	/// the value it read before that change existed.
	///
	/// <para>
	/// The interleaving here is fixed rather than raced, because the point is not that it can
	/// happen but that nothing detects it when it does. Adding a concurrency token to
	/// <c>LSCoreEntity</c> would turn the second <c>Update</c> into a
	/// <c>DbUpdateConcurrencyException</c>; today it is a silent overwrite.
	/// </para>
	/// </summary>
	[Fact]
	public void A_lost_update_is_neither_detected_nor_reported()
	{
		var id = Insert("original");

		using var firstContext = CreateContext();
		using var secondContext = CreateContext();
		var first = new LSCoreRepositoryBase<TestEntity>(firstContext).Get(id);
		var second = new LSCoreRepositoryBase<TestEntity>(secondContext).Get(id);

		first.Name = "renamed by the first writer";
		new LSCoreRepositoryBase<TestEntity>(firstContext).Update(first);

		second.Rank = 42;
		Should.NotThrow(() => new LSCoreRepositoryBase<TestEntity>(secondContext).Update(second));

		var stored = Read(id);
		stored.Rank.ShouldBe(42);
		// The first writer's rename is gone, and neither writer was told.
		stored.Name.ShouldBe("original");
	}

	/// <summary>
	/// A soft delete racing an update is the same story from the other side: <c>SoftDelete</c>
	/// clears <c>IsActive</c> and <c>Update</c> writes it back from the copy it loaded, so
	/// whichever commits last decides whether the row still exists.
	/// </summary>
	[Fact]
	public void An_update_holding_a_stale_copy_resurrects_a_soft_deleted_row()
	{
		var id = Insert("original");

		using var updateContext = CreateContext();
		var stale = new LSCoreRepositoryBase<TestEntity>(updateContext).Get(id);

		using var deleteContext = CreateContext();
		new LSCoreRepositoryBase<TestEntity>(deleteContext).SoftDelete(id);
		Read(id).IsActive.ShouldBeFalse();

		stale.Name = "renamed";
		new LSCoreRepositoryBase<TestEntity>(updateContext).Update(stale);

		Read(id).IsActive.ShouldBeTrue();
	}

	private long Insert(string name)
	{
		using var context = CreateContext();
		var entity = new TestEntity { Name = name };
		new LSCoreRepositoryBase<TestEntity>(context).Insert(entity);
		return entity.Id;
	}

	private TestEntity Read(long id)
	{
		using var context = CreateContext();
		return context.Set<TestEntity>().AsNoTracking().Single(x => x.Id == id);
	}

	private TestDbContext CreateContext() =>
		new(
			new DbContextOptionsBuilder<TestDbContext>()
				.UseSqlite($"Data Source={_databasePath};Default Timeout=30")
				.Options
		);

	public void Dispose()
	{
		SqliteConnection.ClearAllPools();

		foreach (var suffix in new[] { "", "-wal", "-shm" })
			try
			{
				File.Delete(_databasePath + suffix);
			}
			catch (IOException)
			{
				// A leftover temporary file is not worth failing a green test over.
			}
	}
}
