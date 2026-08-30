using System.Reflection;
using LSCore.DependencyInjection.Tests.Fixtures;
using LSCore.TestKit.GlobalState;
using Shouldly;
using Xunit;

namespace LSCore.DependencyInjection.Tests;

public class AssemblyScanningTests : GlobalStateTestBase
{
	private static readonly Assembly ThisAssembly = typeof(AssemblyScanningTests).Assembly;

	private static IEnumerable<string> ScannedNames() =>
		LSCoreGlobalState.AssembliesToBeScanned.Select(x => x.GetName().Name!);

	[Fact]
	public void Scan_includes_the_calling_assembly_by_default()
	{
		DiTestHost.Scan();

		LSCoreGlobalState.IncludeCallingAssembly.ShouldBeTrue();
		LSCoreGlobalState.AssembliesToBeScanned.ShouldContain(ThisAssembly);
	}

	[Fact]
	public void DisableCallingAssembly_excludes_the_calling_assembly()
	{
		DiTestHost.Scan(options: x => x.Scan.DisableCallingAssembly());

		LSCoreGlobalState.AssembliesToBeScanned.ShouldNotContain(ThisAssembly);
		LSCoreGlobalState.AssembliesToBeScanned.ShouldBeEmpty();
	}

	[Fact]
	public void Scan_project_root_name_selects_assemblies_by_prefix()
	{
		DiTestHost.Scan("LSCore.Mapper", x => x.Scan.DisableCallingAssembly());

		ScannedNames()
			.ShouldBe(["LSCore.Mapper.Contracts", "LSCore.Mapper.Domain"], ignoreOrder: true);
	}

	// The XML doc on SetShouldScanAssemblyPredicate says rules defined there are applied *after*
	// the default project-root-name rule. They are not: AddLSCoreDependencyInjection installs the
	// prefix predicate first and then invokes the options callback, so a user predicate
	// overwrites it outright. LSCore.Mapper.* is nowhere in the result below.
	[Fact]
	public void SetShouldScanAssemblyPredicate_replaces_the_project_root_name_filter()
	{
		DiTestHost.Scan(
			"LSCore.Mapper",
			x =>
			{
				x.Scan.DisableCallingAssembly();
				x.Scan.SetShouldScanAssemblyPredicate(a =>
					a.GetName().Name == "LSCore.Validation.Domain"
				);
			}
		);

		ScannedNames().ShouldBe(["LSCore.Validation.Domain"]);
	}

	// StartsWith("") is always true, so an empty root name opts into every assembly next to the
	// test binary rather than none of them.
	[Fact]
	public void Scan_empty_project_root_name_matches_every_assembly()
	{
		DiTestHost.Scan("", x => x.Scan.DisableCallingAssembly());

		var dllCount = Directory.GetFiles(AppContext.BaseDirectory, "*.dll").Length;
		LSCoreGlobalState.AssembliesToBeScanned.Count.ShouldBe(dllCount);
	}

	[Fact]
	public void Scan_null_project_root_name_throws()
	{
		Should.Throw<ArgumentNullException>(() => DiTestHost.Scan(null!));
	}

	// Every *.dll beside the test binary goes through Assembly.LoadFrom before the predicate ever
	// runs, and nothing catches the failure -- so one unmanaged or truncated file in the output
	// directory takes the whole application down at startup, even when the predicate would have
	// rejected it anyway.
	[Fact]
	public void Scan_unloadable_dll_in_the_base_directory_throws_BadImageFormatException()
	{
		var path = Path.Combine(
			AppContext.BaseDirectory,
			$"lscore-malformed-{Guid.NewGuid():N}.dll"
		);
		File.WriteAllText(path, "this is not a managed assembly");

		try
		{
			Should.Throw<BadImageFormatException>(() => DiTestHost.Scan());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void Scan_registers_types_from_the_assemblies_it_selected()
	{
		var services = DiTestHost.Scan("LSCore.Mapper");

		services.ShouldContain(x => x.ServiceType == typeof(ISimpleService));
		LSCoreGlobalState
			.AssembliesToBeScanned.Select(x => x.GetName().Name)
			.ShouldContain("LSCore.Mapper.Domain");
	}
}
