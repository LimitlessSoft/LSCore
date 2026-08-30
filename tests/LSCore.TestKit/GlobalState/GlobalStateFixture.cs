namespace LSCore.TestKit.GlobalState;

/// <summary>
/// Collection fixture for <see cref="GlobalStateCollection"/>. Snapshots LSCore's process-global
/// state when the collection starts and restores it when the collection finishes, so a test run
/// leaves the process as it found it.
///
/// Per-test isolation is <see cref="GlobalStateTestBase"/>'s job, not this fixture's -- a
/// collection fixture is constructed once for the whole collection.
/// </summary>
public sealed class GlobalStateFixture : IDisposable
{
	private readonly LSCoreGlobalState.Snapshot _snapshot = LSCoreGlobalState.Capture();

	public GlobalStateFixture() => LSCoreGlobalState.Reset();

	public void Dispose() => _snapshot.Restore();
}
