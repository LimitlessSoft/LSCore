using BenchmarkDotNet.Attributes;
using LSCore.DependencyInjection;
using LSCore.Mapper.Contracts;
using LSCore.Mapper.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace LSCore.Benchmarks;

/// <summary>
/// <c>ToMappedList</c> is <c>source.Select(x =&gt; x.ToMapped&lt;,&gt;())</c>, and every
/// <c>ToMapped</c> is a container resolution: a dictionary lookup and a cast through
/// <c>IServiceProvider.GetService</c> for each element. <see cref="ResolveOnce"/> is the same work
/// with the mapper resolved a single time, so the difference is the per-element cost of going
/// through the container.
/// </summary>
[MemoryDiagnoser]
public class MapperBenchmarks
{
	private readonly List<Source> _source =
	[
		.. Enumerable.Range(0, 10_000).Select(i => new Source($"n{i}")),
	];

	[GlobalSetup]
	public void Setup() =>
		Container.ServiceProvider = new ServiceCollection()
			.AddSingleton<ILSCoreMapper<Source, Destination>, SourceMapper>()
			.BuildServiceProvider();

	[Benchmark(Baseline = true)]
	public List<Destination> ToMappedList() => _source.ToMappedList<Source, Destination>();

	[Benchmark]
	public List<Destination> ResolveOnce()
	{
		var mapper =
			(ILSCoreMapper<Source, Destination>)
				Container.ServiceProvider!.GetService(typeof(ILSCoreMapper<Source, Destination>))!;

		return [.. _source.Select(mapper.ToMapped)];
	}

	public sealed record Source(string Name);

	public sealed record Destination(string Name);

	public sealed class SourceMapper : ILSCoreMapper<Source, Destination>
	{
		public Destination ToMapped(Source source) => new(source.Name);
	}
}
