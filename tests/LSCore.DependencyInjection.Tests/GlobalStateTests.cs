using System.Reflection;
using LSCore.DependencyInjection.Tests.Fixtures;
using LSCore.Mapper.Contracts;
using LSCore.Mapper.Domain;
using LSCore.TestKit.GlobalState;
using LSCore.Validation.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace LSCore.DependencyInjection.Tests;

public class GlobalStateTests : GlobalStateTestBase
{
	[Fact]
	public void Constants_start_at_their_defaults_in_every_test()
	{
		LSCoreGlobalState.WithDefaultConventions.ShouldBeTrue();
		LSCoreGlobalState.IncludeCallingAssembly.ShouldBeTrue();
		LSCoreGlobalState.IncludeLSCoreMappers.ShouldBeTrue();
		LSCoreGlobalState.IncludeLSCoreValidators.ShouldBeTrue();
		LSCoreGlobalState.ShouldScanAssemblyPredicate.ShouldBeNull();
		LSCoreGlobalState.AssembliesToBeScanned.ShouldBeEmpty();
		Container.ServiceProvider.ShouldBeNull();
	}

	// The assembly list is static, so a second AddLSCoreDependencyInjection call appends to what
	// the first one left behind. Distinct() at scan time keeps the duplicate from being scanned
	// twice, but the list itself keeps growing for the life of the process.
	[Fact]
	public void AddLSCoreDependencyInjection_called_twice_appends_the_calling_assembly_again()
	{
		DiTestHost.Scan();
		DiTestHost.Scan();

		LSCoreGlobalState
			.AssembliesToBeScanned.Count(x => x == typeof(GlobalStateTests).Assembly)
			.ShouldBe(2);
	}

	// ...and calling it twice on the same builder registers everything twice, because Distinct()
	// only dedupes assemblies, not the registrations produced from them.
	[Fact]
	public void AddLSCoreDependencyInjection_called_twice_on_one_builder_duplicates_registrations()
	{
		var builder = DiTestHost.Create();
		builder.AddLSCoreDependencyInjection(DiTestHost.NoMatchingRoot);
		builder.AddLSCoreDependencyInjection(DiTestHost.NoMatchingRoot);

		builder.Services.Count(x => x.ServiceType == typeof(ISimpleService)).ShouldBe(2);
	}

	// A second builder in the same process inherits the first builder's accumulated assembly
	// list, so it gets registrations for assemblies it never asked for.
	[Fact]
	public void AddLSCoreDependencyInjection_on_a_second_builder_reuses_the_accumulated_assemblies()
	{
		DiTestHost.Scan("LSCore.Mapper");

		var second = DiTestHost.Scan(options: x => x.Scan.DisableCallingAssembly());

		LSCoreGlobalState
			.AssembliesToBeScanned.Select(x => x.GetName().Name)
			.ShouldContain("LSCore.Mapper.Domain");
		second.ShouldContain(x => x.ServiceType == typeof(ISimpleService));
	}

	// Options write to static Constants, so an option set for one builder is still in force for
	// the next one -- with no way to opt back in. This is exactly the leak GlobalStateTestBase
	// exists to contain.
	[Fact]
	public void Options_set_on_one_builder_still_apply_to_the_next_builder()
	{
		DiTestHost.Scan(options: x => x.Scan.DisableDefaultConventions());

		var second = DiTestHost.Scan();

		LSCoreGlobalState.WithDefaultConventions.ShouldBeFalse();
		second.ShouldNotContain(x => x.ServiceType == typeof(ISimpleService));
	}

	[Fact]
	public void Validate_without_UseLSCoreDependencyInjection_throws()
	{
		Container.ServiceProvider.ShouldBeNull();

		Should
			.Throw<InvalidOperationException>(() => new SimpleRequest { Name = "x" }.Validate())
			.Message.ShouldContain("UseLSCoreDependencyInjection");
	}

	[Fact]
	public void ToMapped_without_UseLSCoreDependencyInjection_throws()
	{
		Container.ServiceProvider.ShouldBeNull();

		Should
			.Throw<InvalidOperationException>(() =>
				new MapperSource().ToMapped<MapperSource, MapperDestination>()
			)
			.Message.ShouldContain("UseLSCoreDependencyInjection");
	}

	// It resolves IServiceProvider out of the host rather than handing over host.Services, so
	// what lands in Container is the root scope, not the ServiceProvider object itself. The two
	// resolve identically; only reference equality tells them apart.
	[Fact]
	public void UseLSCoreDependencyInjection_publishes_the_hosts_root_scope()
	{
		var builder = DiTestHost.Create();
		builder.AddLSCoreDependencyInjection(DiTestHost.NoMatchingRoot);
		using var host = builder.Build();

		host.UseLSCoreDependencyInjection();

		Container.ServiceProvider.ShouldNotBeNull();
		Container.ServiceProvider.ShouldBeSameAs(host.Services.GetService<IServiceProvider>());
		Container.ServiceProvider.ShouldNotBeSameAs(host.Services);
		Container
			.ServiceProvider.GetService<ILSCoreMapper<MapperSource, MapperDestination>>()
			.ShouldBeSameAs(
				host.Services.GetService<ILSCoreMapper<MapperSource, MapperDestination>>()
			);
	}

	[Fact]
	public void UseLSCoreDependencyInjection_makes_Validate_and_ToMapped_resolve()
	{
		var builder = DiTestHost.Create();
		builder.AddLSCoreDependencyInjection(DiTestHost.NoMatchingRoot);
		using var host = builder.Build();
		host.UseLSCoreDependencyInjection();

		Should.NotThrow(() => new SimpleRequest { Name = "x" }.Validate());
		new MapperSource().ToMapped<MapperSource, MapperDestination>().ShouldNotBeNull();
	}

	// Container.ServiceProvider is the root provider, never a scope. Mappers and validators are
	// singletons so nothing breaks today, but anything scoped is unreachable through Container.
	[Fact]
	public void Container_holds_the_root_provider_so_scoped_services_cannot_be_resolved()
	{
		var builder = DiTestHost.Create();
		builder.ConfigureContainer(
			new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateScopes = true })
		);
		builder.AddLSCoreDependencyInjection(DiTestHost.NoMatchingRoot);
		builder.Services.AddScoped<IScopedProbe, ScopedProbeImplementation>();
		using var host = builder.Build();
		host.UseLSCoreDependencyInjection();

		Should.Throw<InvalidOperationException>(() =>
			Container.ServiceProvider!.GetService(typeof(IScopedProbe))
		);
		using var scope = host.Services.CreateScope();
		scope.ServiceProvider.GetRequiredService<IScopedProbe>().ShouldNotBeNull();
	}

	// A plain List<T> with no synchronisation, mutated by AddLSCoreDependencyInjection from
	// whatever thread calls it. Two hosts starting concurrently in one process can lose entries
	// or tear the list outright; the type is the evidence, since a race is not something a test
	// can assert on deterministically.
	[Fact]
	public void AssembliesToBeScanned_is_an_unsynchronised_list()
	{
		LSCoreGlobalState.AssembliesToBeScanned.ShouldBeOfType<List<Assembly>>();
	}
}
