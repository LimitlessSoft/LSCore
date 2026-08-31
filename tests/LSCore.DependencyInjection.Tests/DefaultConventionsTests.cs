using LSCore.DependencyInjection.Tests.Fixtures;
using LSCore.DependencyInjection.Tests.Fixtures.Foreign;
using LSCore.TestKit.GlobalState;
using LSCore.Validation.Domain;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.DependencyInjection.Tests;

public class DefaultConventionsTests : GlobalStateTestBase
{
	[Fact]
	public void Scan_class_implementing_same_named_interface_registers_it_as_transient()
	{
		var services = DiTestHost.Scan();

		var descriptors = services.Where(x => x.ServiceType == typeof(ISimpleService)).ToList();

		var descriptor = descriptors.ShouldHaveSingleItem();
		descriptor.ImplementationType.ShouldBe(typeof(SimpleService));
		descriptor.Lifetime.ShouldBe(ServiceLifetime.Transient);
	}

	[Fact]
	public void Scan_conventional_service_resolves_a_new_instance_every_time()
	{
		using var provider = DiTestHost.Provider();

		provider
			.GetRequiredService<ISimpleService>()
			.ShouldNotBeSameAs(provider.GetRequiredService<ISimpleService>());
	}

	[Fact]
	public void Scan_abstract_class_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ServiceType == typeof(IAbstractCandidate));
	}

	[Fact]
	public void Scan_open_generic_class_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ImplementationType == typeof(GenericCandidate<>));
	}

	[Fact]
	public void Scan_struct_implementing_same_named_interface_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ServiceType == typeof(IStructCandidate));
	}

	[Fact]
	public void Scan_interface_matching_the_convention_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ServiceType == typeof(IIEchoContract));
	}

	// The match is equality on Type.Name, not containment. Loosening it to Contains would bind
	// SubstringCandidate to ISubstringCandidateExtra, which is the false-positive the mapper
	// scanner already has -- so this is what keeps the default scanner from acquiring it too.
	[Fact]
	public void Scan_interface_merely_containing_the_conventional_name_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ServiceType == typeof(ISubstringCandidateExtra));
		services.ShouldNotContain(x => x.ImplementationType == typeof(SubstringCandidate));
	}

	[Fact]
	public void Scan_class_whose_interface_name_does_not_match_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ImplementationType == typeof(Orphan));
	}

	[Fact]
	public void Scan_class_with_several_interfaces_registers_only_the_matching_one()
	{
		var services = DiTestHost.Scan();

		services
			.Where(x => x.ImplementationType == typeof(MultiFace))
			.Select(x => x.ServiceType)
			.ShouldBe([typeof(IMultiFace)]);
	}

	[Fact]
	public void Scan_nested_class_is_registered_under_its_short_name()
	{
		var services = DiTestHost.Scan();

		services
			.Where(x => x.ServiceType == typeof(INestedCandidate))
			.ToList()
			.ShouldHaveSingleItem()
			.ImplementationType.ShouldBe(typeof(Outer.NestedCandidate));
	}

	// The convention compares Type.Name only, so an interface from a completely unrelated
	// namespace binds just as readily as the one sitting next to the class.
	[Fact]
	public void Scan_matches_interface_name_across_namespaces()
	{
		var services = DiTestHost.Scan();

		services
			.Where(x => x.ServiceType == typeof(ICrossNamespace))
			.ToList()
			.ShouldHaveSingleItem()
			.ImplementationType.ShouldBe(typeof(CrossNamespace));
	}

	// Two classes with the same name in different namespaces both bind to the same interface.
	// Nothing errors and nothing warns -- the container simply keeps both, and the last one
	// registered is the one a single-service resolve hands back.
	[Fact]
	public void Scan_two_same_named_classes_both_register_and_the_last_one_wins()
	{
		var services = DiTestHost.Scan();
		var expectedWinner = services
			.Last(x => x.ServiceType == typeof(IAmbiguousService))
			.ImplementationType;

		using var provider = services.BuildServiceProvider();

		services.Count(x => x.ServiceType == typeof(IAmbiguousService)).ShouldBe(2);
		provider.GetServices<IAmbiguousService>().Count().ShouldBe(2);
		provider.GetRequiredService<IAmbiguousService>().ShouldBeOfType(expectedWinner!);
	}

	// A validator that also matches the default convention lands in the container twice, under
	// two service types and two lifetimes. Resolving through the interface therefore gives a
	// different object than Validate() uses.
	[Fact]
	public void Scan_class_matching_two_conventions_is_registered_twice()
	{
		var services = DiTestHost.Scan();

		services
			.Where(x => x.ImplementationType == typeof(DoubleBoundValidator))
			.Select(x => (x.ServiceType, x.Lifetime))
			.ShouldBe(
				[
					(typeof(IDoubleBoundValidator), ServiceLifetime.Transient),
					(typeof(LSCoreValidatorBase<DoubleBoundRequest>), ServiceLifetime.Singleton),
				],
				ignoreOrder: true
			);

		using var provider = services.BuildServiceProvider();
		provider
			.GetRequiredService<IDoubleBoundValidator>()
			.ShouldNotBeSameAs(
				provider.GetRequiredService<LSCoreValidatorBase<DoubleBoundRequest>>()
			);
	}

	[Fact]
	public void DisableDefaultConventions_suppresses_every_conventional_registration()
	{
		var services = DiTestHost.Scan(options: x => x.Scan.DisableDefaultConventions());

		services.ShouldNotContain(x => x.ServiceType == typeof(ISimpleService));
		services.ShouldNotContain(x => x.ServiceType == typeof(IMultiFace));
		services.ShouldNotContain(x => x.ServiceType == typeof(IDoubleBoundValidator));
	}

	[Fact]
	public void DisableDefaultConventions_leaves_the_other_conventions_running()
	{
		var services = DiTestHost.Scan(options: x => x.Scan.DisableDefaultConventions());

		services.ShouldContain(x =>
			x.ServiceType == typeof(LSCoreValidatorBase<DoubleBoundRequest>)
		);
	}
}
