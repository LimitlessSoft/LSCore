using Xunit;

namespace LSCore.TestKit.GlobalState;

/// <summary>
/// The single non-parallel collection every test touching LSCore's global state belongs to.
///
/// <para>
/// That means anything calling <c>AddLSCoreDependencyInjection</c>,
/// <c>UseLSCoreDependencyInjection</c>, <c>Validate()</c> or <c>ToMapped()</c>, and anything
/// reading or writing <c>Container.ServiceProvider</c>. Parallel execution is disabled for the
/// whole collection, because the state being mutated is process-wide.
/// </para>
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GlobalStateCollection : ICollectionFixture<GlobalStateFixture>
{
	public const string Name = "GlobalState";
}
