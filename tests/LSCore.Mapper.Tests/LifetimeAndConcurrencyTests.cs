using System.Collections.Concurrent;
using LSCore.DependencyInjection;
using LSCore.Mapper.Contracts;
using LSCore.Mapper.Domain;
using LSCore.Mapper.Tests.Support;
using LSCore.TestKit.GlobalState;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace LSCore.Mapper.Tests;

public class LifetimeAndConcurrencyTests : GlobalStateTestBase
{
	[Fact]
	public void Scanner_registers_mappers_as_singletons()
	{
		using var host = BuildScannedHost();

		var first = Container.ServiceProvider!.GetService<
			ILSCoreMapper<ScannedSource, ScannedDto>
		>();
		var second = Container.ServiceProvider!.GetService<
			ILSCoreMapper<ScannedSource, ScannedDto>
		>();

		first.ShouldBeOfType<ScannedMapper>();
		second.ShouldBeSameAs(first);
	}

	[Fact]
	public void ToMapped_uses_the_same_mapper_instance_across_calls()
	{
		using var host = BuildScannedHost();

		var first = new ScannedSource { Name = "a" }.ToMapped<ScannedSource, ScannedDto>();
		var second = new ScannedSource { Name = "b" }.ToMapped<ScannedSource, ScannedDto>();

		first.MapperInstanceId.ShouldBe(second.MapperInstanceId);
	}

	[Fact]
	public void ToMapped_called_concurrently_maps_every_caller_correctly()
	{
		var mapper = new RecordingMapper();
		var provider = TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>>(mapper)
		);
		const int callers = 200;
		var results = new ConcurrentBag<string>();

		Parallel.For(
			0,
			callers,
			i =>
				results.Add(
					new Person { Name = $"person-{i}" }
						.ToMapped<Person, PersonDto>()
						.Name
				)
		);

		results.Order().ShouldBe(Enumerable.Range(0, callers).Select(i => $"person-{i}").Order());
		mapper.Calls.ShouldBe(callers);
		provider.RequestsFor<ILSCoreMapper<Person, PersonDto>>().ShouldBe(callers);
	}

	[Fact]
	public void ToMapped_called_concurrently_shares_one_mapper_instance_across_threads()
	{
		// The singleton lifetime is the whole safety story: there is no per-call or per-scope
		// instance, so a mapper that keeps mutable state on itself is shared by every concurrent
		// caller in the process. Mappers have to be stateless -- nothing enforces it.
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<ScannedSource, ScannedDto>, ScannedMapper>()
		);
		var instanceIds = new ConcurrentBag<Guid>();

		Parallel.For(
			0,
			200,
			i =>
				instanceIds.Add(
					new ScannedSource { Name = $"s-{i}" }
						.ToMapped<ScannedSource, ScannedDto>()
						.MapperInstanceId
				)
		);

		instanceIds.Count.ShouldBe(200);
		instanceIds.Distinct().ShouldHaveSingleItem();
	}

	/// <summary>
	/// Runs the real convention scanner over this test assembly and publishes the resulting
	/// provider through <see cref="Container"/>, exactly as an application would.
	/// </summary>
	private static IHost BuildScannedHost()
	{
		var builder = Host.CreateApplicationBuilder();
		builder.AddLSCoreDependencyInjection("LSCore.Mapper.Tests");

		var host = builder.Build();
		host.UseLSCoreDependencyInjection();
		return host;
	}
}
