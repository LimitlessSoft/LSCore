namespace LSCore.PropertyTests;

/// <summary>
/// Conventions every property in this project follows.
///
/// <para>
/// <b>Determinism.</b> CsCheck seeds each worker from a thread-local PCG, so a run is not
/// reproducible by pinning a seed -- passing <c>seed:</c> only replays that one case first and
/// then carries on randomly. A property here is therefore only allowed in if it holds for
/// <em>every</em> value the generator can produce; where the implementation stops holding, the
/// generator is narrowed and the exclusion is spelled out in a comment next to it. That is what
/// keeps the suite from failing one run in fifty.
/// </para>
///
/// <para>
/// <b>Replaying a failure.</b> CsCheck shrinks the counterexample and puts it in the failure
/// message together with <c>CsCheck_Seed=...</c>. Set that as an environment variable
/// (<c>CsCheck_Seed=... dotnet test</c>) to replay the exact case.
/// </para>
///
/// <para>
/// <b>Cost.</b> The whole solution suite runs in a couple of seconds and must stay there, so
/// <see cref="Iterations"/> is the budget: the default 100 samples for pure logic, and an explicit
/// <c>iter:</c> for anything that hashes, builds a host or goes through an HTTP pipeline.
/// </para>
/// </summary>
internal static class Iterations
{
	/// <summary>Properties over pure in-process logic. This is also CsCheck's own default.</summary>
	internal const int Pure = 100;

	/// <summary>Properties that build an <c>HttpClient</c> and run a request through a handler.</summary>
	internal const int Http = 50;

	/// <summary>
	/// Properties that hash a password. Even at the lowest work factor BCrypt is deliberately
	/// expensive, so this is the smallest sample that still exercises the generator.
	/// </summary>
	internal const int Bcrypt = 20;
}
