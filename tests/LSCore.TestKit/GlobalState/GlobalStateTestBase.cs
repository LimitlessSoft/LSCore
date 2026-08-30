using Xunit;

namespace LSCore.TestKit.GlobalState;

/// <summary>
/// Base class for tests that touch LSCore's process-global state. Joins the non-parallel
/// <see cref="GlobalStateCollection"/> and resets the state both before and after every test, so
/// one test's scanning options or registered service provider can never reach the next.
///
/// <code>
/// public class MyDiTests : GlobalStateTestBase
/// {
///     [Fact]
///     public void Something() { /* Constants and Container start clean here */ }
/// }
/// </code>
///
/// Reset happens on the way out as well as on the way in, so a test that fails partway through
/// still leaves a clean process behind.
/// </summary>
[Collection(GlobalStateCollection.Name)]
public abstract class GlobalStateTestBase : IDisposable
{
	protected GlobalStateTestBase() => LSCoreGlobalState.Reset();

	public virtual void Dispose()
	{
		LSCoreGlobalState.Reset();
		GC.SuppressFinalize(this);
	}
}
