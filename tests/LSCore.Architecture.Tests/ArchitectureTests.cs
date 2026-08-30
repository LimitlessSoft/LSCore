using System.Reflection;
using Microsoft.AspNetCore.Http;
using NetArchTest.Rules;
using Shouldly;
using Xunit;

namespace LSCore.Architecture.Tests;

/// <summary>
/// CLAUDE.md states the layering as Contracts -> Domain -> DependencyInjection. Until now nothing
/// enforced it: a Contracts package that quietly starts depending on its own Domain drags an
/// implementation into every consumer that only wanted the interfaces.
/// </summary>
public class ArchitectureTests
{
	/// <summary>
	/// LSCore.DependencyInjection is a standalone package of generic-host helpers, not the DI layer
	/// of a feature. Domain projects are allowed to use it, so the layering rules skip it.
	/// </summary>
	private const string SharedDependencyInjectionPackage = "LSCore.DependencyInjection";

	private static IEnumerable<Assembly> ContractsAssemblies =>
		ShippedAssemblies.All.Where(a => Name(a).EndsWith(".Contracts", StringComparison.Ordinal));

	private static IEnumerable<Assembly> DomainAssemblies =>
		ShippedAssemblies.All.Where(a => Name(a).EndsWith(".Domain", StringComparison.Ordinal));

	private static string[] DependencyInjectionNamespaces =>
		ShippedAssemblies
			.Names.Where(n =>
				n.EndsWith(".DependencyInjection", StringComparison.Ordinal)
				&& n != SharedDependencyInjectionPackage
			)
			.ToArray();

	private static string[] DomainNamespaces =>
		ShippedAssemblies
			.Names.Where(n => n.EndsWith(".Domain", StringComparison.Ordinal))
			.ToArray();

	[Fact]
	public void Contracts_assemblies_do_not_depend_on_Domain_or_DependencyInjection()
	{
		foreach (var assembly in ContractsAssemblies)
			ShouldNotDependOn(assembly, [.. DomainNamespaces, .. DependencyInjectionNamespaces]);
	}

	[Fact]
	public void Domain_assemblies_do_not_depend_on_DependencyInjection()
	{
		foreach (var assembly in DomainAssemblies)
			ShouldNotDependOn(assembly, DependencyInjectionNamespaces);
	}

	[Fact]
	public void No_LSCore_assembly_depends_on_a_sample_app()
	{
		// Sample apps consume the libraries, never the other way round. NetArchTest matches on the
		// type-name prefix, so the sample root namespace is enough.
		foreach (var assembly in ShippedAssemblies.All)
			ShouldNotDependOn(assembly, ["Sample."]);
	}

	[Fact]
	public void No_LSCore_project_references_a_sample_app()
	{
		var offenders = RepoLayout
			.SourceProjects.Where(p => !p.IsSampleApp)
			.SelectMany(p => p.ProjectReferenceNames.Select(r => (p.Name, Reference: r)))
			.Where(x => x.Reference.StartsWith("Sample.", StringComparison.Ordinal))
			.Select(x => $"{x.Name} -> {x.Reference}")
			.ToArray();

		offenders.ShouldBeEmpty("A library must never reference a sample app.");
	}

	[Fact]
	public void The_LSCore_project_graph_has_no_cycles()
	{
		var byName = RepoLayout.SourceProjects.ToDictionary(p => p.Name);
		var cycles = new List<string>();

		foreach (var start in RepoLayout.PackableProjects)
		{
			var path = new List<string>();
			if (FindCycle(start.Name, byName, path, []))
				cycles.Add(string.Join(" -> ", path));
		}

		cycles.ShouldBeEmpty("A reference cycle between LSCore projects.");
	}

	[Fact]
	public void Middleware_classes_are_named_Middleware()
	{
		// An ASP.NET Core middleware is recognised by convention, not by an interface: a class whose
		// constructor takes a RequestDelegate. The name is all a consumer has to go on.
		var misnamed = ShippedAssemblies
			.All.SelectMany(a => a.GetExportedTypes())
			.Where(t =>
				t.GetConstructors()
					.Any(c =>
						c.GetParameters().Any(p => p.ParameterType == typeof(RequestDelegate))
					)
			)
			.Where(t => !StripGenericArity(t.Name).EndsWith("Middleware", StringComparison.Ordinal))
			.Select(t => t.FullName!)
			.ToArray();

		misnamed.ShouldBeEmpty("Middleware classes must be named *Middleware.");
	}

	[Fact]
	public void Middleware_lives_in_the_DependencyInjection_layer()
	{
		var misplaced = ShippedAssemblies
			.All.SelectMany(a => a.GetExportedTypes().Select(t => (Assembly: Name(a), Type: t)))
			.Where(x =>
				StripGenericArity(x.Type.Name).EndsWith("Middleware", StringComparison.Ordinal)
			)
			.Where(x => !x.Assembly.EndsWith(".DependencyInjection", StringComparison.Ordinal))
			.Select(x => $"{x.Type.FullName} in {x.Assembly}")
			.ToArray();

		misplaced.ShouldBeEmpty(
			"Middleware belongs in the DependencyInjection layer that registers it."
		);
	}

	[Fact]
	public void DI_entry_points_are_Add_or_Use_extension_methods_on_a_host_builder_type()
	{
		// The documented shape from CLAUDE.md: builder.Add{Feature}() to register, app.Use{Feature}()
		// to add middleware. Anything public that extends one of these types and is not named that
		// way is an entry point a consumer will not find in the docs.
		string[] hostBuilderTypes =
		[
			"WebApplicationBuilder",
			"IHostApplicationBuilder",
			"WebApplication",
			"IHost",
			"ILoggingBuilder",
		];

		var offenders = ShippedAssemblies
			.All.SelectMany(a => a.GetExportedTypes())
			.Where(t => t.IsSealed && t.IsAbstract) // static classes; only they can hold extensions
			.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
			.Where(m =>
				m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false)
			)
			.Where(m => hostBuilderTypes.Contains(m.GetParameters()[0].ParameterType.Name))
			.Where(m =>
				!m.Name.StartsWith("Add", StringComparison.Ordinal)
				&& !m.Name.StartsWith("Use", StringComparison.Ordinal)
			)
			.Select(m => $"{m.DeclaringType!.FullName}.{m.Name}")
			.ToArray();

		offenders.ShouldBeEmpty("Registration extensions are Add*; pipeline extensions are Use*.");
	}

	[Fact]
	public void Every_DependencyInjection_package_exposes_an_LSCore_prefixed_entry_point()
	{
		// The Add/Use name carries the LSCore prefix so it is obvious in a consumer's Program.cs
		// which package a call came from.
		var withoutEntryPoint = ShippedAssemblies
			.All.Where(a => Name(a).EndsWith(".DependencyInjection", StringComparison.Ordinal))
			.Where(a =>
				!a.GetExportedTypes()
					.SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
					.Any(m =>
						m.Name.StartsWith("AddLSCore", StringComparison.Ordinal)
						|| m.Name.StartsWith("UseLSCore", StringComparison.Ordinal)
					)
			)
			.Select(Name)
			.ToArray();

		withoutEntryPoint.ShouldBeEmpty(
			"A DependencyInjection package with no AddLSCore*/UseLSCore* method registers nothing."
		);
	}

	[Fact]
	public void Public_types_live_under_a_namespace_matching_their_assembly()
	{
		var strays = ShippedAssemblies
			.All.SelectMany(a => a.GetExportedTypes().Select(t => (Assembly: Name(a), Type: t)))
			.Where(x =>
				x.Type.Namespace is null
				|| (
					x.Type.Namespace != x.Assembly
					&& !x.Type.Namespace.StartsWith(x.Assembly + ".", StringComparison.Ordinal)
				)
			)
			.Select(x => $"{x.Type.FullName} in {x.Assembly}")
			.ToArray();

		strays.ShouldBeEmpty(
			"A public type outside its assembly's namespace is unfindable from the package name."
		);
	}

	private static void ShouldNotDependOn(Assembly assembly, string[] forbidden)
	{
		// A namespace equal to the assembly's own is never a violation of its own layering rule.
		var others = forbidden.Where(n => n != Name(assembly)).ToArray();
		if (others.Length == 0)
			return;

		var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(others).GetResult();

		result.IsSuccessful.ShouldBeTrue(
			$"{Name(assembly)} depends on a layer above it: "
				+ string.Join(", ", result.FailingTypeNames ?? [])
		);
	}

	private static bool FindCycle(
		string project,
		IReadOnlyDictionary<string, ProjectFile> byName,
		List<string> path,
		HashSet<string> visited
	)
	{
		path.Add(project);
		if (!visited.Add(project))
			return true;

		if (byName.TryGetValue(project, out var file))
			foreach (var reference in file.ProjectReferenceNames)
				if (FindCycle(reference, byName, path, visited))
					return true;

		path.RemoveAt(path.Count - 1);
		visited.Remove(project);
		return false;
	}

	private static string Name(Assembly assembly) => assembly.GetName().Name!;

	// Reflection spells a generic type's name "LSCoreAuthRoleMiddleware`2".
	private static string StripGenericArity(string typeName) => typeName.Split('`', 2)[0];
}
