using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;

namespace LSCore.Benchmarks;

/// <summary>
/// Entry point for the LSCore performance baselines. These are not a CI gate -- they are a record
/// of what the hot paths cost, so a regression is visible rather than inferred.
///
/// <code>
/// dotnet run -c Release --project tests/LSCore.Benchmarks -- --filter '*'
/// dotnet run -c Release --project tests/LSCore.Benchmarks -- --filter '*Mapper*' --job long
/// </code>
///
/// The default job is BenchmarkDotNet's short one: three iterations after a single warmup, which
/// is enough to see an order of magnitude change and cheap enough that a run finishes in minutes.
/// Pass <c>--job default</c> for publication-quality numbers.
/// </summary>
public static class Program
{
	public static void Main(string[] args) =>
		BenchmarkSwitcher
			.FromAssembly(typeof(Program).Assembly)
			.Run(args, DefaultConfig.Instance.AddJob(Job.ShortRun.AsDefault()));
}
