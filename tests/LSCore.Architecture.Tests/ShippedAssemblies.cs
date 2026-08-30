using System.Reflection;

namespace LSCore.Architecture.Tests;

/// <summary>
/// The compiled form of the 28 published packages. LSCore.TestKit references every one of them, so
/// they are all next to the test binaries and load by simple name; no project ever sets
/// AssemblyName, so the assembly name is always the project name.
/// </summary>
internal static class ShippedAssemblies
{
	internal static IReadOnlyList<Assembly> All { get; } =
		RepoLayout.PackableProjects.Select(p => Assembly.Load(new AssemblyName(p.Name))).ToArray();

	internal static IReadOnlyList<string> Names { get; } =
		All.Select(a => a.GetName().Name!).ToArray();

	internal static Assembly Named(string name) => All.Single(a => a.GetName().Name == name);
}
