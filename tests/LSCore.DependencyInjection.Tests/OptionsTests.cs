using LSCore.TestKit.GlobalState;
using Shouldly;
using Xunit;

namespace LSCore.DependencyInjection.Tests;

public class OptionsTests : GlobalStateTestBase
{
	public enum DisableSwitch
	{
		DefaultConventions,
		CallingAssembly,
		DtoMappers,
		Validators,
	}

	[Fact]
	public void Options_expose_a_scanning_section_on_construction()
	{
		new LSCoreDependencyInjectionOptions().Scan.ShouldNotBeNull();
	}

	[Theory]
	[InlineData(DisableSwitch.DefaultConventions, false, true, true, true)]
	[InlineData(DisableSwitch.CallingAssembly, true, false, true, true)]
	[InlineData(DisableSwitch.DtoMappers, true, true, false, true)]
	[InlineData(DisableSwitch.Validators, true, true, true, false)]
	public void Disable_method_flips_only_the_flag_it_names(
		DisableSwitch which,
		bool defaultConventions,
		bool callingAssembly,
		bool mappers,
		bool validators
	)
	{
		var scan = new LSCoreDependencyInjectionOptions().Scan;

		switch (which)
		{
			case DisableSwitch.DefaultConventions:
				scan.DisableDefaultConventions();
				break;
			case DisableSwitch.CallingAssembly:
				scan.DisableCallingAssembly();
				break;
			case DisableSwitch.DtoMappers:
				scan.DisableLSCoreDtoMappers();
				break;
			case DisableSwitch.Validators:
				scan.DisableLSCoreValidators();
				break;
		}

		LSCoreGlobalState.WithDefaultConventions.ShouldBe(defaultConventions);
		LSCoreGlobalState.IncludeCallingAssembly.ShouldBe(callingAssembly);
		LSCoreGlobalState.IncludeLSCoreMappers.ShouldBe(mappers);
		LSCoreGlobalState.IncludeLSCoreValidators.ShouldBe(validators);
	}

	// Every option setter writes straight to the internal static Constants class. Constructing an
	// options object and calling a setter changes the whole process, with no builder in sight and
	// no way to undo it.
	[Fact]
	public void Options_mutate_process_wide_state_rather_than_their_own_instance()
	{
		var first = new LSCoreDependencyInjectionOptions();
		first.Scan.DisableDefaultConventions();

		var second = new LSCoreDependencyInjectionOptions();

		LSCoreGlobalState.WithDefaultConventions.ShouldBeFalse();
		second.Scan.ShouldNotBeSameAs(first.Scan);
	}

	[Fact]
	public void SetShouldScanAssemblyPredicate_stores_the_predicate_globally()
	{
		Func<System.Reflection.Assembly, bool> predicate = _ => true;

		new LSCoreDependencyInjectionOptions().Scan.SetShouldScanAssemblyPredicate(predicate);

		LSCoreGlobalState.ShouldScanAssemblyPredicate.ShouldBeSameAs(predicate);
	}

	// AddLSCoreDependencyInjection installs the project-root-name predicate before it invokes the
	// caller's options, so the predicate is never null by the time the scan reads it.
	[Fact]
	public void AddLSCoreDependencyInjection_always_installs_a_scan_predicate()
	{
		DiTestHost.Scan();

		LSCoreGlobalState.ShouldScanAssemblyPredicate.ShouldNotBeNull();
	}
}
