using LSCore.DependencyInjection.Tests.Fixtures;
using LSCore.TestKit.GlobalState;
using LSCore.Validation.Contracts;
using LSCore.Validation.Domain;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.DependencyInjection.Tests;

public class ValidatorConventionsTests : GlobalStateTestBase
{
	// Registration is against the base class, not ILSCoreValidator<T>, because Validate() looks
	// the validator up by LSCoreValidatorBase<T>.
	[Fact]
	public void Scan_validator_is_registered_against_its_closed_base_class()
	{
		var services = DiTestHost.Scan();

		var descriptor = services
			.Where(x => x.ServiceType == typeof(LSCoreValidatorBase<SimpleRequest>))
			.ToList()
			.ShouldHaveSingleItem();
		descriptor.ImplementationType.ShouldBe(typeof(SimpleRequestValidator));
		descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
	}

	[Fact]
	public void Scan_validator_is_not_registered_against_the_validator_interface()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ServiceType == typeof(ILSCoreValidator<SimpleRequest>));
	}

	[Fact]
	public void Scan_validator_resolves_the_same_instance_every_time()
	{
		using var provider = DiTestHost.Provider();

		provider
			.GetRequiredService<LSCoreValidatorBase<SimpleRequest>>()
			.ShouldBeSameAs(provider.GetRequiredService<LSCoreValidatorBase<SimpleRequest>>());
	}

	[Fact]
	public void Scan_grandchild_validator_is_found_by_walking_the_base_chain()
	{
		var services = DiTestHost.Scan();

		services
			.Where(x => x.ServiceType == typeof(LSCoreValidatorBase<InheritedRequest>))
			.Select(x => x.ImplementationType)
			.ShouldBe(
				[typeof(InheritedRequestValidator), typeof(SpecialInheritedRequestValidator)],
				ignoreOrder: true
			);
	}

	// Two validators for the same request type is not an error; the container keeps both and
	// Validate() silently gets whichever was registered last.
	[Fact]
	public void Scan_with_child_and_grandchild_validators_resolves_the_last_registered()
	{
		var services = DiTestHost.Scan();
		var expectedWinner = services
			.Last(x => x.ServiceType == typeof(LSCoreValidatorBase<InheritedRequest>))
			.ImplementationType;

		using var provider = services.BuildServiceProvider();

		provider
			.GetRequiredService<LSCoreValidatorBase<InheritedRequest>>()
			.ShouldBeOfType(expectedWinner!);
	}

	// The base-chain walk stops at the first generic base whose definition name *contains*
	// "LSCoreValidatorBase", then returns. A user base class with that substring in its name
	// therefore captures the registration, and LSCoreValidatorBase<ShimRequest> -- the type
	// Validate() actually asks for -- is never registered at all.
	[Fact]
	public void Scan_stops_at_the_nearest_matching_base_even_when_it_is_not_LSCoreValidatorBase()
	{
		var services = DiTestHost.Scan();

		services.ShouldContain(x =>
			x.ServiceType == typeof(ExtendedLSCoreValidatorBaseShim<ShimRequest>)
			&& x.ImplementationType == typeof(ShimRequestValidator)
		);
		services.ShouldNotContain(x => x.ServiceType == typeof(LSCoreValidatorBase<ShimRequest>));
	}

	[Fact]
	public void Scan_open_generic_validator_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ImplementationType == typeof(OpenValidator<>));
		services.ShouldNotContain(x =>
			x.ServiceType == typeof(LSCoreValidatorBase<OpenValidatorRequest>)
		);
	}

	[Fact]
	public void Scan_abstract_validator_is_not_registered()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x =>
			x.ServiceType == typeof(LSCoreValidatorBase<AbstractRequest>)
		);
	}

	[Fact]
	public void Scan_class_with_a_non_matching_base_chain_registers_nothing()
	{
		var services = DiTestHost.Scan();

		services.ShouldNotContain(x => x.ImplementationType == typeof(DeepLeaf));
	}

	[Fact]
	public void DisableLSCoreValidators_suppresses_validator_registration()
	{
		var services = DiTestHost.Scan(options: x => x.Scan.DisableLSCoreValidators());

		services.ShouldNotContain(x => x.ServiceType == typeof(LSCoreValidatorBase<SimpleRequest>));
		services.ShouldNotContain(x =>
			x.ServiceType == typeof(ExtendedLSCoreValidatorBaseShim<ShimRequest>)
		);
	}

	[Fact]
	public void DisableLSCoreValidators_leaves_the_other_conventions_running()
	{
		var services = DiTestHost.Scan(options: x => x.Scan.DisableLSCoreValidators());

		services.ShouldContain(x => x.ServiceType == typeof(ISimpleService));
	}
}
