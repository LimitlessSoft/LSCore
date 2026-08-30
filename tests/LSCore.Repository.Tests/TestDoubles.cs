using LSCore.Repository.Contracts;
using Microsoft.EntityFrameworkCore;

namespace LSCore.Repository.Tests;

/// <summary>
/// Wraps a real context so tests can count <see cref="ILSCoreDbContext.SaveChanges"/> calls and
/// inspect the change tracker at the moment the repository saves. Everything else is passed
/// straight through, so the repository still runs against a real database.
/// </summary>
internal sealed class RecordingDbContext<TContext>(TContext inner) : ILSCoreDbContext
	where TContext : DbContext, ILSCoreDbContext
{
	public TContext Inner => inner;

	public int SaveChangesCallCount { get; private set; }

	/// <summary>Runs just before the inner save, while the change tracker still holds the pending write.</summary>
	public Action<TContext>? BeforeSaveChanges { get; set; }

	public DbSet<T> Set<T>()
		where T : class => inner.Set<T>();

	public int SaveChanges()
	{
		SaveChangesCallCount++;
		BeforeSaveChanges?.Invoke(inner);
		return inner.SaveChanges();
	}
}

/// <summary>
/// A sequence that records how many times it was enumerated, for proving the repository
/// materialises its input once instead of walking it per operation.
/// </summary>
internal sealed class CountingEnumerable<T>(IEnumerable<T> source) : IEnumerable<T>
{
	public int EnumerationCount { get; private set; }

	public IEnumerator<T> GetEnumerator()
	{
		EnumerationCount++;
		return source.GetEnumerator();
	}

	System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
		GetEnumerator();
}

internal sealed class FixedCurrentUserProvider(long? currentUserId) : ILSCoreCurrentUserProvider
{
	public long? CurrentUserId => currentUserId;
}
