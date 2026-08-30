using System.ComponentModel;
using BenchmarkDotNet.Attributes;
using LSCore.Common.Extensions;

namespace LSCore.Benchmarks;

/// <summary>
/// <c>GetDescription</c> memoises its reflection in a static dictionary keyed by
/// (enum type, member name), so a defined member costs one <c>ToString()</c> and one concurrent
/// dictionary lookup after the first call.
///
/// <para>
/// Two cases never reach the cache, because a miss is not stored: a value that is not a defined
/// member, and a flags combination that is not itself a member. Those re-run
/// <c>Type.GetField</c> on every single call, which is what
/// <see cref="UndefinedValue"/> and <see cref="FlagCombination"/> measure against
/// <see cref="CachedMember"/>.
/// </para>
/// </summary>
[MemoryDiagnoser]
public class EnumDescriptionBenchmarks
{
	[Benchmark(Baseline = true)]
	public string? CachedMember() =>
		Documented.First.GetDescriptionOrDefault(DefaultValueType.Self);

	[Benchmark]
	public string? UndefinedValue() =>
		((Documented)999).GetDescriptionOrDefault(DefaultValueType.Self);

	[Benchmark]
	public string? FlagCombination() =>
		(Combinable.First | Combinable.Second).GetDescriptionOrDefault(DefaultValueType.Self);

	public enum Documented
	{
		[Description("first")]
		First,
	}

	[Flags]
	public enum Combinable
	{
		[Description("first")]
		First = 1,

		[Description("second")]
		Second = 2,
	}
}
