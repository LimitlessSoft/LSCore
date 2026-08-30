using System.Text.RegularExpressions;
using Shouldly;
using Xunit;

namespace LSCore.Architecture.Tests;

/// <summary>
/// The release has three independent moving parts — the csproj, LSCore.Build and the publish
/// workflow — and a package that falls out of any one of them silently never ships. These are the
/// checks from .claude/skills/release/scripts/preflight.sh, moved here so they gate every PR
/// instead of only the releases where someone remembers to run preflight.
/// </summary>
public class PackagingMetadataTests
{
	[Fact]
	public void Every_publishable_project_has_a_pack_job_in_the_publish_workflow()
	{
		var missing = RepoLayout
			.PackableProjects.Where(p => !RepoLayout.PackedProjectPaths.Contains(p.RelativePath))
			.Select(p => p.RelativePath)
			.ToArray();

		missing.ShouldBeEmpty(
			"These projects declare a <Description> so they are meant to ship, but no `dotnet pack` "
				+ "step in pack-and-publish-nuget.yml packs them — they would silently never publish."
		);
	}

	[Fact]
	public void Every_pack_job_points_at_a_project_that_exists()
	{
		var broken = RepoLayout
			.PackedProjectPaths.Where(path => !File.Exists(Path.Combine(RepoLayout.Root, path)))
			.ToArray();

		broken.ShouldBeEmpty("pack-and-publish-nuget.yml packs projects that are not on disk.");
	}

	[Fact]
	public void Every_pack_job_points_at_a_project_that_is_publishable()
	{
		var packablePaths = RepoLayout.PackableProjects.Select(p => p.RelativePath).ToHashSet();

		var notPublishable = RepoLayout
			.PackedProjectPaths.Where(path => !packablePaths.Contains(path))
			.ToArray();

		notPublishable.ShouldBeEmpty(
			"pack-and-publish-nuget.yml packs these projects but they carry no <Description>, so the "
				+ "package would ship without one."
		);
	}

	[Fact]
	public void The_number_of_pack_jobs_equals_the_number_of_publishable_projects()
	{
		RepoLayout.PackedProjectPaths.Count.ShouldBe(
			RepoLayout.PackableProjects.Count,
			"LSCore ships one package per publishable project; the workflow and the project set "
				+ "have to stay 1:1."
		);
	}

	[Fact]
	public void No_pack_job_is_declared_twice()
	{
		var duplicated = RepoLayout
			.PackedProjectPaths.GroupBy(path => path)
			.Where(g => g.Count() > 1)
			.Select(g => g.Key)
			.ToArray();

		duplicated.ShouldBeEmpty("Two pack jobs for one project push the same nupkg twice.");
	}

	[Fact]
	public void Every_publishable_project_sets_the_package_metadata_NuGet_requires()
	{
		var incomplete = RepoLayout
			.PackableProjects.Select(p => new
			{
				p.RelativePath,
				Missing = new[]
				{
					("RepositoryUrl", p.Property("RepositoryUrl")),
					("PackageLicenseFile", p.Property("PackageLicenseFile")),
					("PackageReadmeFile", p.Property("PackageReadmeFile")),
				}
					.Where(pair => string.IsNullOrWhiteSpace(pair.Item2))
					.Select(pair => pair.Item1)
					.ToArray(),
			})
			.Where(x => x.Missing.Length > 0)
			.Select(x => $"{x.RelativePath}: {string.Join(", ", x.Missing)}")
			.ToArray();

		incomplete.ShouldBeEmpty(
			"PackageLicenseFile or PackageReadmeFile missing makes `dotnet pack` fail outright; "
				+ "RepositoryUrl missing ships a package with no link back to the source."
		);
	}

	[Fact]
	public void Every_publishable_project_packs_the_license_and_the_readme()
	{
		// PackageLicenseFile/PackageReadmeFile only name the files. Without a None/Content item
		// marked Pack the files are not in the nupkg and the pack fails.
		var incomplete = RepoLayout
			.PackableProjects.Where(p =>
				!p.PackedFiles.Contains("LICENSE") || !p.PackedFiles.Contains("README.md")
			)
			.Select(p => $"{p.RelativePath}: packs [{string.Join(", ", p.PackedFiles)}]")
			.ToArray();

		incomplete.ShouldBeEmpty(
			"Every publishable project needs a <None Include=\"..\\..\\LICENSE\"> and a "
				+ "<Content Include=\"..\\..\\README.md\">, both with <Pack>True</Pack>."
		);
	}

	[Fact]
	public void All_publishable_projects_carry_the_same_version()
	{
		var versions = RepoLayout
			.PackableProjects.GroupBy(p => p.Property("Version"))
			.OrderByDescending(g => g.Count())
			.ToArray();

		versions.Length.ShouldBe(
			1,
			"LSCore ships every package on one synchronized version. Out of step: "
				+ string.Join(
					"; ",
					versions
						.Skip(1)
						.Select(g => $"{g.Key} in {string.Join(", ", g.Select(p => p.Name))}")
				)
		);
	}

	[Fact]
	public void Every_project_in_the_repository_targets_the_same_framework()
	{
		// There is no Directory.Build.props under src/, so every project file there carries its own
		// <TargetFramework> and a retarget has to touch each one. A single missed csproj builds
		// fine on its own and only surfaces as a restore failure in a consumer. The test projects
		// inherit theirs from tests/Directory.Build.props, which is checked separately below.
		var offTarget = RepoLayout
			.SourceProjects.Where(p => p.TargetFramework != RepoLayout.TargetFramework)
			.Select(p => $"{p.RelativePath} -> {p.TargetFramework ?? "(none)"}")
			.ToArray();

		offTarget.ShouldBeEmpty(
			$"The packages target {RepoLayout.TargetFramework}; these projects were left behind by "
				+ "a retarget."
		);

		var testsProps = File.ReadAllText(
			Path.Combine(RepoLayout.Root, "tests", "Directory.Build.props")
		);

		testsProps.ShouldContain(
			$"<TargetFramework>{RepoLayout.TargetFramework}</TargetFramework>",
			customMessage: "tests/Directory.Build.props targets a different framework than the "
				+ "packages, so the suite is not exercising what ships."
		);
	}

	[Fact]
	public void LSCore_Build_carries_the_same_version_as_the_packages()
	{
		// LSCore.Build ships nothing, but the version bump tool rewrites it alongside the packages,
		// so a mismatch means the bump only got half the tree.
		RepoLayout
			.BuildProject.Property("Version")
			.ShouldBe(RepoLayout.PackableProjects[0].Property("Version"));
	}

	[Fact]
	public void No_test_project_is_publishable()
	{
		var publishable = RepoLayout
			.TestProjects.Where(p => p.IsPackable)
			.Select(p => p.RelativePath)
			.ToArray();

		publishable.ShouldBeEmpty(
			"The release preflight treats a <Description> as \"this ships to NuGet\", so a test "
				+ "project that declares one would be picked up as a missing publish job."
		);
	}

	[Fact]
	public void No_sample_app_is_publishable()
	{
		var publishable = RepoLayout
			.SourceProjects.Where(p => p.IsSampleApp && p.IsPackable)
			.Select(p => p.RelativePath)
			.ToArray();

		publishable.ShouldBeEmpty("Sample apps are documentation, not packages.");
	}

	/// <summary>
	/// The two projects LSCore.Build does not build. Both ship to NuGet, so a compile error in
	/// either survives a `dotnet build src/LSCore.Build` and is only caught by the solution build.
	/// Fold them into LSCore.Build and this list becomes empty — the assertion below is written so
	/// that closing the gap makes the test fail and tells you to delete the entry.
	/// </summary>
	private static readonly string[] knownProjectsMissingFromLSCoreBuild =
	[
		"LSCore.Common.Contracts",
		"LSCore.Common.Extensions",
	];

	[Fact]
	public void Every_publishable_project_except_the_known_gap_is_built_by_LSCore_Build()
	{
		var reachable = ProjectsBuiltByLSCoreBuild();

		var unreachable = RepoLayout
			.PackableProjects.Where(p => !reachable.Contains(p.Name))
			.Select(p => p.Name)
			.Order(StringComparer.Ordinal)
			.ToArray();

		unreachable.ShouldBe(
			knownProjectsMissingFromLSCoreBuild.Order(StringComparer.Ordinal),
			Case.Sensitive,
			"Publishable projects LSCore.Build neither references nor reaches transitively. If you "
				+ "have just added one to LSCore.Build, drop it from "
				+ nameof(knownProjectsMissingFromLSCoreBuild)
		);
	}

	[Fact]
	public void Every_workflow_installs_an_SDK_that_can_build_the_target_framework()
	{
		// A push to main runs 28 independent pack-and-push jobs with nothing else gating them, so
		// an SDK left a major behind is not discovered until packages are already going to
		// nuget.org -- and a partial failure publishes some packages at the new version and not
		// others. Cheaper to catch it here.
		var expected = $"{RepoLayout.TargetFrameworkMajor}.0.x";

		var stale = RepoLayout
			.Workflows.SelectMany(w =>
				Regex
					.Matches(w.Value, @"dotnet-version:\s*'(?<sdk>[^']+)'")
					.Select(m => (Workflow: w.Key, Sdk: m.Groups["sdk"].Value))
			)
			.Where(v => v.Sdk != expected)
			.Select(v => $"{v.Workflow} -> {v.Sdk}")
			.Order(StringComparer.Ordinal)
			.ToArray();

		stale.ShouldBeEmpty(
			$"The solution targets {RepoLayout.TargetFramework}, so every workflow must install "
				+ $"the {expected} SDK."
		);
	}

	[Fact]
	public void Every_sample_app_Dockerfile_uses_a_base_image_matching_the_target_framework()
	{
		// The samples are the documentation people copy from, and an image tag a major behind
		// fails at `docker build` rather than at compile time, so nothing else in the repo
		// catches it.
		var expectedTag = $"{RepoLayout.TargetFrameworkMajor}.0";

		var stale = RepoLayout
			.SampleAppDockerfiles.SelectMany(f =>
				Regex
					.Matches(
						f.Value,
						@"FROM mcr\.microsoft\.com/dotnet/(?<image>[\w.-]+):(?<tag>[\w.-]+)"
					)
					.Select(m =>
						(File: f.Key, Image: m.Groups["image"].Value, Tag: m.Groups["tag"].Value)
					)
			)
			.Where(r => r.Tag != expectedTag)
			.Select(r => $"{r.File} -> {r.Image}:{r.Tag}")
			.Order(StringComparer.Ordinal)
			.ToArray();

		stale.ShouldBeEmpty(
			$"The samples target {RepoLayout.TargetFramework}, so their base images must be "
				+ $"tagged {expectedTag}."
		);
	}

	[Fact]
	public void Every_sample_app_has_a_Dockerfile()
	{
		var withoutDockerfile = RepoLayout
			.SourceProjects.Where(p => p.IsSampleApp)
			.Where(p =>
				!RepoLayout.SampleAppDockerfiles.ContainsKey(
					$"{Path.GetDirectoryName(p.RelativePath)!.Replace('\\', '/')}/Dockerfile"
				)
			)
			.Select(p => p.RelativePath)
			.ToArray();

		withoutDockerfile.ShouldBeEmpty(
			"Every sample app ships a Dockerfile; a new one added without it is the one that gets "
				+ "left behind on the next framework bump."
		);
	}

	[Fact]
	public void Every_pack_job_installs_the_SDK()
	{
		// One job that forgot the setup step packs on whatever the runner image happens to ship,
		// which is how a single package silently ends up built by a different SDK than the rest.
		var packJobs = Regex.Matches(
			RepoLayout.Workflows["pack-and-publish-nuget.yml"],
			@"dotnet pack \S+\.csproj"
		);

		var setupSteps = Regex.Matches(
			RepoLayout.Workflows["pack-and-publish-nuget.yml"],
			@"dotnet-version:"
		);

		setupSteps.Count.ShouldBe(
			packJobs.Count,
			"Every `dotnet pack` job in pack-and-publish-nuget.yml needs its own Setup .NET step."
		);
	}

	// LSCore.Build names 24 of the 28 packages directly; the rest come along as transitive project
	// references, which is enough for the release build to compile them.
	private static HashSet<string> ProjectsBuiltByLSCoreBuild()
	{
		var byName = RepoLayout.SourceProjects.ToDictionary(p => p.Name);
		var reachable = new HashSet<string>(StringComparer.Ordinal);
		var pending = new Queue<string>(RepoLayout.BuildProject.ProjectReferenceNames);

		while (pending.Count > 0)
		{
			var name = pending.Dequeue();
			if (!reachable.Add(name) || !byName.TryGetValue(name, out var project))
				continue;

			foreach (var reference in project.ProjectReferenceNames)
				pending.Enqueue(reference);
		}

		return reachable;
	}
}
