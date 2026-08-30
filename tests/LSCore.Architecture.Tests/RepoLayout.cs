using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LSCore.Architecture.Tests;

/// <summary>
/// The repository as the release process sees it: the project files on disk and the publish
/// workflow that packs them. The packaging tests read these rather than the build output, because
/// a release is driven by what the csproj and the workflow say, not by what happened to compile.
/// </summary>
internal static class RepoLayout
{
	internal static string Root { get; } = FindRoot();

	/// <summary>Every csproj under src/, sample apps included.</summary>
	internal static IReadOnlyList<ProjectFile> SourceProjects { get; } = Load("src");

	/// <summary>Every csproj under tests/.</summary>
	internal static IReadOnlyList<ProjectFile> TestProjects { get; } = Load("tests");

	/// <summary>
	/// The publishable projects. A <c>&lt;Description&gt;</c> is what marks a project as shipping
	/// to NuGet — the same signal the release preflight uses.
	/// </summary>
	internal static IReadOnlyList<ProjectFile> PackableProjects { get; } =
		SourceProjects.Where(p => p.IsPackable).ToArray();

	/// <summary>The meta-project that has to reference every package so a release builds them all.</summary>
	internal static ProjectFile BuildProject { get; } =
		SourceProjects.Single(p => p.Name == "LSCore.Build");

	/// <summary>
	/// The framework every shipped project targets, e.g. <c>net10.0</c>. There is no
	/// Directory.Build.props under src/, so each csproj carries its own
	/// <c>&lt;TargetFramework&gt;</c> — this reads the one the packages agree on, and
	/// <see cref="ArchitectureTests"/> is what proves they do agree.
	/// </summary>
	internal static string TargetFramework { get; } =
		PackableProjects
			.Select(p => p.TargetFramework)
			.GroupBy(tfm => tfm, StringComparer.Ordinal)
			.OrderByDescending(g => g.Count())
			.First()
			.Key
		?? throw new InvalidOperationException("No <TargetFramework> in any package.");

	/// <summary>
	/// The major version of <see cref="TargetFramework"/> as a string, e.g. <c>10</c>. The
	/// runtime-aligned Microsoft packages version in lockstep with it.
	/// </summary>
	internal static string TargetFrameworkMajor { get; } =
		TargetFramework.Replace("net", "").Split('.')[0];

	internal static string PackWorkflowPath { get; } =
		Path.Combine(Root, ".github", "workflows", "pack-and-publish-nuget.yml");

	/// <summary>Every sample app Dockerfile, by repo-relative path.</summary>
	internal static IReadOnlyDictionary<string, string> SampleAppDockerfiles { get; } =
		Directory
			.EnumerateFiles(
				Path.Combine(Root, "src", "SampleApps"),
				"Dockerfile",
				SearchOption.AllDirectories
			)
			.OrderBy(path => path, StringComparer.Ordinal)
			.ToDictionary(
				path => Path.GetRelativePath(Root, path).Replace('\\', '/'),
				File.ReadAllText,
				StringComparer.Ordinal
			);

	/// <summary>Every GitHub Actions workflow, by file name.</summary>
	internal static IReadOnlyDictionary<string, string> Workflows { get; } =
		Directory
			.EnumerateFiles(Path.Combine(Root, ".github", "workflows"), "*.yml")
			// GetFileName is string? in the abstract; every path here comes from EnumerateFiles
			// and always has one.
			.ToDictionary(
				path => Path.GetFileName(path)!,
				File.ReadAllText,
				StringComparer.Ordinal
			);

	/// <summary>Repo-relative project paths named by a <c>dotnet pack</c> step in the publish workflow.</summary>
	internal static IReadOnlyList<string> PackedProjectPaths { get; } =
		Regex
			.Matches(File.ReadAllText(PackWorkflowPath), @"dotnet pack (?<project>\S+\.csproj)")
			.Select(m => m.Groups["project"].Value)
			.ToArray();

	// Walk up from the test binaries until LSCore.sln turns up, so the suite runs from any output
	// directory and from any worktree without a hardcoded path.
	private static string FindRoot()
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (
			directory is not null && !File.Exists(Path.Combine(directory.FullName, "LSCore.sln"))
		)
			directory = directory.Parent;

		return directory?.FullName
			?? throw new InvalidOperationException(
				$"No LSCore.sln found above {AppContext.BaseDirectory}."
			);
	}

	private static ProjectFile[] Load(string folder) =>
		Directory
			.EnumerateFiles(Path.Combine(Root, folder), "*.csproj", SearchOption.AllDirectories)
			.OrderBy(path => path, StringComparer.Ordinal)
			.Select(path => new ProjectFile(path))
			.ToArray();
}

/// <summary>A single project file, parsed once and queried by the packaging and dependency tests.</summary>
internal sealed class ProjectFile
{
	private readonly XElement root;

	internal ProjectFile(string absolutePath)
	{
		RelativePath = Path.GetRelativePath(RepoLayout.Root, absolutePath).Replace('\\', '/');
		Name = Path.GetFileNameWithoutExtension(absolutePath);
		root = XDocument.Load(absolutePath).Root!;
	}

	/// <summary>Repo-relative and forward-slashed, so it compares directly against the workflow.</summary>
	internal string RelativePath { get; }

	internal string Name { get; }

	internal bool IsSampleApp =>
		RelativePath.StartsWith("src/SampleApps/", StringComparison.Ordinal);

	internal bool IsPackable => Property("Description") is not null;

	/// <summary>The framework this project targets, e.g. <c>net10.0</c>.</summary>
	internal string? TargetFramework => Property("TargetFramework");

	internal string? Property(string name) => root.Descendants(name).FirstOrDefault()?.Value;

	/// <summary>Declared NuGet dependencies, id to version.</summary>
	internal IReadOnlyDictionary<string, string> PackageReferences =>
		root.Descendants("PackageReference")
			.ToDictionary(e => Attr(e, "Include"), e => e.Attribute("Version")?.Value ?? "");

	/// <summary>Names of the projects this one references, without path or extension.</summary>
	internal IReadOnlyList<string> ProjectReferenceNames =>
		root.Descendants("ProjectReference")
			.Select(e => Path.GetFileNameWithoutExtension(Attr(e, "Include").Replace('\\', '/')))
			.ToArray();

	internal IReadOnlyList<string> FrameworkReferences =>
		root.Descendants("FrameworkReference").Select(e => Attr(e, "Include")).ToArray();

	/// <summary>
	/// File names pulled into the package by a <c>None</c> or <c>Content</c> item — LICENSE and
	/// README.md. Without <c>Pack</c> set the item copies to the output but never reaches the nupkg.
	/// </summary>
	internal IReadOnlyList<string> PackedFiles =>
		root.Descendants()
			.Where(e =>
				(e.Name == "None" || e.Name == "Content")
				&& e.Elements("Pack").Any(p => p.Value == "True")
			)
			.Select(e => Path.GetFileName(Attr(e, "Include").Replace('\\', '/')))
			.ToArray();

	private static string Attr(XElement element, string name) =>
		element.Attribute(name)?.Value ?? "";
}
