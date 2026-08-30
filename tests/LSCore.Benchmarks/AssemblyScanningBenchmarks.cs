using System.Collections;
using System.Reflection;
using BenchmarkDotNet.Attributes;
using LSCore.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LSCore.Benchmarks;

/// <summary>
/// Application startup cost. <c>AddLSCoreDependencyInjection</c> runs <c>Assembly.LoadFrom</c> over
/// every dll in the base directory, then <c>GetTypes()</c> over the assemblies that matched, and
/// tests three conventions against each type. The parameter is the prefix that decides how many
/// assemblies survive the filter, which is the number that grows as an application does.
/// </summary>
[MemoryDiagnoser]
public class AssemblyScanningBenchmarks
{
	/// <summary>
	/// <c>Zzz</c> matches nothing (the load and the filter, and no type scanning at all),
	/// <c>LSCore.Benchmarks</c> matches this assembly, <c>LSCore.</c> matches every LSCore
	/// assembly in the output directory.
	/// </summary>
	[Params("Zzz", "LSCore.Benchmarks", "LSCore.")]
	public string ProjectRootName { get; set; } = "Zzz";

	[Benchmark]
	public int Scan()
	{
		var builder = Host.CreateEmptyApplicationBuilder(null);
		builder.AddLSCoreDependencyInjection(ProjectRootName);
		return builder.Services.Count;
	}

	/// <summary>
	/// The assembly list is static and is never cleared, so without this every iteration would
	/// scan everything the previous ones queued and the benchmark would measure its own history.
	/// It is internal, hence the reflection; nothing in the shipped API can reset it.
	/// </summary>
	[IterationCleanup]
	public void ClearTheStaticAssemblyList()
	{
		var constants = typeof(Container).Assembly.GetType("LSCore.DependencyInjection.Constants")!;
		var configuration = constants
			.GetProperty("Configuration", BindingFlags.NonPublic | BindingFlags.Static)!
			.GetValue(null)!;

		(
			(IList)
				configuration
					.GetType()
					.GetProperty("AssembliesToBeScanned")!
					.GetValue(configuration)!
		).Clear();
	}
}
