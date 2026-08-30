using System.Reflection;
using LSCore.DependencyInjection;

namespace LSCore.TestKit.GlobalState;

/// <summary>
/// Reads and resets the process-global state LSCore.DependencyInjection keeps in its internal
/// <c>Constants</c> class, plus <see cref="Container.ServiceProvider"/>.
///
/// <para>
/// <b>Why this exists.</b> <c>Constants</c> is a static class of static mutable properties,
/// <c>Constants.Configuration.AssembliesToBeScanned</c> is a static list that every
/// <c>AddLSCoreDependencyInjection</c> call appends to, and <c>Container.ServiceProvider</c> is a
/// static settable property. So a test that calls <c>AddLSCoreDependencyInjection</c>,
/// <c>Validate()</c> or <c>ToMapped()</c> mutates state shared with every other test in the
/// process. xUnit runs test classes in parallel, which would make that flaky in ways that are
/// very expensive to debug.
/// </para>
///
/// <para>
/// <b>Every test touching any of that must join the non-parallel collection.</b> Derive the test
/// class from <see cref="GlobalStateTestBase"/>, which resets before and after each test, or at
/// minimum annotate it <c>[Collection(GlobalStateCollection.Name)]</c>.
/// </para>
///
/// Access is direct rather than reflective because LSCore.DependencyInjection grants
/// <c>InternalsVisibleTo</c> to this assembly and to LSCore.DependencyInjection.Tests.
/// </summary>
public static class LSCoreGlobalState
{
	/// <summary>The values <c>Constants</c> has when the process starts.</summary>
	private const bool DefaultWithDefaultConventions = true;
	private const bool DefaultIncludeCallingAssembly = true;
	private const bool DefaultIncludeLSCoreMappers = true;
	private const bool DefaultIncludeLSCoreValidators = true;

	public static bool WithDefaultConventions => Constants.WithDefaultConventions;
	public static bool IncludeCallingAssembly => Constants.IncludeCallingAssembly;
	public static bool IncludeLSCoreMappers => Constants.IncludeLSCoreMappers;
	public static bool IncludeLSCoreValidators => Constants.IncludeLSCoreValidators;
	public static Func<Assembly, bool>? ShouldScanAssemblyPredicate =>
		Constants.ShouldScanAssemblyPredicate;

	/// <summary>
	/// The assemblies queued for scanning. This is the live list, not a copy -- it is what
	/// accumulates across <c>AddLSCoreDependencyInjection</c> calls.
	/// </summary>
	public static IReadOnlyList<Assembly> AssembliesToBeScanned =>
		Constants.Configuration.AssembliesToBeScanned;

	/// <summary>
	/// Puts every piece of LSCore global state back to the value it has in a freshly started
	/// process: default scanning options, an empty assembly list and no service provider.
	/// </summary>
	public static void Reset()
	{
		Constants.WithDefaultConventions = DefaultWithDefaultConventions;
		Constants.IncludeCallingAssembly = DefaultIncludeCallingAssembly;
		Constants.IncludeLSCoreMappers = DefaultIncludeLSCoreMappers;
		Constants.IncludeLSCoreValidators = DefaultIncludeLSCoreValidators;
		Constants.ShouldScanAssemblyPredicate = null;
		Constants.Configuration.AssembliesToBeScanned.Clear();
		Container.ServiceProvider = null;
	}

	/// <summary>
	/// Captures the current state so it can be restored later. Used by
	/// <see cref="GlobalStateFixture"/> to leave the process as it found it.
	/// </summary>
	public static Snapshot Capture() =>
		new(
			Constants.WithDefaultConventions,
			Constants.IncludeCallingAssembly,
			Constants.IncludeLSCoreMappers,
			Constants.IncludeLSCoreValidators,
			Constants.ShouldScanAssemblyPredicate,
			[.. Constants.Configuration.AssembliesToBeScanned],
			Container.ServiceProvider
		);

	public sealed record Snapshot(
		bool WithDefaultConventions,
		bool IncludeCallingAssembly,
		bool IncludeLSCoreMappers,
		bool IncludeLSCoreValidators,
		Func<Assembly, bool>? ShouldScanAssemblyPredicate,
		IReadOnlyList<Assembly> AssembliesToBeScanned,
		IServiceProvider? ServiceProvider
	)
	{
		public void Restore()
		{
			Constants.WithDefaultConventions = WithDefaultConventions;
			Constants.IncludeCallingAssembly = IncludeCallingAssembly;
			Constants.IncludeLSCoreMappers = IncludeLSCoreMappers;
			Constants.IncludeLSCoreValidators = IncludeLSCoreValidators;
			Constants.ShouldScanAssemblyPredicate = ShouldScanAssemblyPredicate;
			Constants.Configuration.AssembliesToBeScanned.Clear();
			Constants.Configuration.AssembliesToBeScanned.AddRange(AssembliesToBeScanned);
			Container.ServiceProvider = ServiceProvider;
		}
	}
}
