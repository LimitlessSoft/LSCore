using LSCore.DependencyInjection.Tests.Fixtures;
using LSCore.Mapper.Contracts;
using LSCore.TestKit.GlobalState;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.DependencyInjection.Tests;

public class MapperConventionsTests : GlobalStateTestBase
{
	[Fact]
	public void Scan_mapper_is_registered_as_singleton()
	{
		var services = DiTestHost.Scan();

		var descriptor = services
			.Where(x => x.ServiceType == typeof(ILSCoreMapper<MapperSource, MapperDestination>))
			.ToList()
			.ShouldHaveSingleItem();
		descriptor.ImplementationType.ShouldBe(typeof(SampleMapper));
		descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
	}

	[Fact]
	public void Scan_mapper_resolves_the_same_instance_every_time()
	{
		using var provider = DiTestHost.Provider();

		provider
			.GetRequiredService<ILSCoreMapper<MapperSource, MapperDestination>>()
			.ShouldBeSameAs(
				provider.GetRequiredService<ILSCoreMapper<MapperSource, MapperDestination>>()
			);
	}

	// Registration is against the closed interface the class actually implements, which is what
	// makes ToMapped<TSource, TDestination>()'s exact-type lookup work.
	[Fact]
	public void Scan_mapper_is_registered_against_the_closed_generic_interface_only()
	{
		using var provider = DiTestHost.Provider();

		provider.GetService<ILSCoreMapper<MapperSource, MapperDestination>>().ShouldNotBeNull();
		provider.GetService<ILSCoreMapper<MapperSource, UnmappedDestination>>().ShouldBeNull();
	}

	[Fact]
	public void Scan_abstract_mapper_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x =>
			x.ServiceType == typeof(ILSCoreMapper<MapperSource, AbstractMapperDestination>)
		);
	}

	[Fact]
	public void Scan_open_generic_mapper_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x =>
			x.ServiceType == typeof(ILSCoreMapper<MapperSource, OpenGenericMapperDestination>)
		);
	}

	// The scanner takes FirstOrDefault of the matching interfaces, so a class implementing two
	// mapper interfaces is reachable through exactly one of them. Which one depends on
	// Type.GetInterfaces() ordering, which the runtime does not specify.
	[Fact]
	public void Scan_mapper_implementing_two_interfaces_registers_only_one_of_them()
	{
		var services = DiTestHost.Scan();
		using var provider = services.BuildServiceProvider();

		services.Count(x => x.ImplementationType == typeof(DualMapper)).ShouldBe(1);

		var resolved = new object?[]
		{
			provider.GetService<ILSCoreMapper<MapperSource, DualDestinationA>>(),
			provider.GetService<ILSCoreMapper<MapperSource, DualDestinationB>>(),
		};
		resolved.Count(x => x is not null).ShouldBe(1);
	}

	// The match is interface.Name.Contains("ILSCoreMapper"), not an exact or open-generic-
	// definition comparison, so any interface with that substring in its name is registered as a
	// singleton mapper. Nothing about this type has anything to do with LSCore mapping.
	[Fact]
	public void Scan_interface_whose_name_merely_contains_ILSCoreMapper_is_registered_as_a_mapper()
	{
		var services = DiTestHost.Scan();

		var descriptor = services
			.Where(x => x.ServiceType == typeof(IMyILSCoreMapperHelper))
			.ToList()
			.ShouldHaveSingleItem();
		descriptor.ImplementationType.ShouldBe(typeof(MapperNamingTrap));
		descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
	}

	[Fact]
	public void DisableLSCoreDtoMappers_suppresses_mapper_registration()
	{
		var services = DiTestHost.Scan(options: x => x.Scan.DisableLSCoreDtoMappers());

		services.ShouldNotContain(x =>
			x.ServiceType == typeof(ILSCoreMapper<MapperSource, MapperDestination>)
		);
		services.ShouldNotContain(x => x.ServiceType == typeof(IMyILSCoreMapperHelper));
	}

	[Fact]
	public void DisableLSCoreDtoMappers_leaves_the_other_conventions_running()
	{
		var services = DiTestHost.Scan(options: x => x.Scan.DisableLSCoreDtoMappers());

		services.ShouldContain(x => x.ServiceType == typeof(ISimpleService));
	}
}
