using Microsoft.Extensions.Time.Testing;

namespace LSCore.TestKit.Time;

/// <summary>
/// Helpers for asserting the audit timestamps LSCore writes.
///
/// <para>
/// <c>LSCoreRepositoryBase</c> takes an optional <see cref="TimeProvider"/>, so prefer
/// <see cref="Fake(DateTimeOffset?)"/> and assert timestamps exactly. The range helpers are for
/// the code paths that still read the clock directly.
/// </para>
/// </summary>
public static class TimeAssertions
{
	/// <summary>A controllable clock pinned to a fixed, unambiguous UTC instant.</summary>
	public static FakeTimeProvider Fake(DateTimeOffset? startingAt = null) =>
		new(startingAt ?? new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

	/// <summary>
	/// True when <paramref name="value"/> is within <paramref name="tolerance"/> of now, for code
	/// that reads the system clock with no seam. Defaults to a generous 30 seconds -- a tight
	/// window here buys nothing and produces failures on a loaded CI machine.
	/// </summary>
	public static bool IsAboutNow(DateTime value, TimeSpan? tolerance = null) =>
		Math.Abs((DateTime.UtcNow - value).TotalMilliseconds)
		<= (tolerance ?? TimeSpan.FromSeconds(30)).TotalMilliseconds;

	/// <summary>True when the two instants are within <paramref name="tolerance"/> of each other.</summary>
	public static bool IsCloseTo(DateTime value, DateTime expected, TimeSpan? tolerance = null) =>
		Math.Abs((expected - value).TotalMilliseconds)
		<= (tolerance ?? TimeSpan.FromSeconds(30)).TotalMilliseconds;
}
