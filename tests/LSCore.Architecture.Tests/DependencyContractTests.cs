using Shouldly;
using Xunit;

namespace LSCore.Architecture.Tests;

/// <summary>
/// A package's declared NuGet dependencies are part of its contract: they land in every consumer's
/// restore graph and drag their own transitive closure along. A ProjectReference build hides that
/// completely, so these tests read the declarations straight out of the csproj files.
/// </summary>
public class DependencyContractTests
{
	/// <summary>
	/// Every NuGet dependency LSCore ships, by project. Adding or bumping one is a deliberate act
	/// that changes what consumers restore, so it changes this table too.
	/// </summary>
	private static readonly Dictionary<string, Dictionary<string, string>> expectedDependencies =
		new()
		{
			["LSCore.ApiClient.Rest"] = [],
			["LSCore.ApiClient.Rest.DependencyInjection"] = [],
			// Reaches AuthenticationSchemeOptions through a FrameworkReference on
			// Microsoft.AspNetCore.App. It used to pin Microsoft.AspNetCore.Authentication 2.3.0,
			// which dragged eight transitive advisories into every consumer — see issue #149.
			["LSCore.Auth.Contracts"] = [],
			["LSCore.Auth.Key.Contracts"] = [],
			["LSCore.Auth.Key.DependencyInjection"] = [],
			["LSCore.Auth.Permission.Contracts"] = [],
			["LSCore.Auth.Permission.DependencyInjection"] = [],
			["LSCore.Auth.Permission.Domain"] = [],
			["LSCore.Auth.Role.Contracts"] = [],
			["LSCore.Auth.Role.DependencyInjection"] = [],
			["LSCore.Auth.Role.Domain"] = [],
			["LSCore.Auth.UserPass.Contracts"] = new()
			{
				["Microsoft.IdentityModel.Tokens"] = "8.22.0",
			},
			["LSCore.Auth.UserPass.DependencyInjection"] = new()
			{
				["Microsoft.AspNetCore.Authentication.JwtBearer"] = "10.0.11",
			},
			["LSCore.Auth.UserPass.Domain"] = new()
			{
				["BCrypt.Net-Next"] = "4.0.3",
				["Microsoft.Extensions.Logging.Abstractions"] = "10.0.11",
				["System.IdentityModel.Tokens.Jwt"] = "8.22.0",
			},
			["LSCore.Common.Contracts"] = [],
			["LSCore.Common.Extensions"] = [],
			["LSCore.DependencyInjection"] = new()
			{
				["Microsoft.Extensions.DependencyInjection.Abstractions"] = "10.0.11",
				["Microsoft.Extensions.Hosting.Abstractions"] = "10.0.11",
			},
			["LSCore.Exceptions"] = [],
			["LSCore.Exceptions.DependencyInjection"] = [],
			["LSCore.Logging"] = [],
			["LSCore.Mapper.Contracts"] = [],
			["LSCore.Mapper.Domain"] = [],
			["LSCore.Repository"] = [],
			["LSCore.Repository.Contracts"] = new()
			{
				["Microsoft.EntityFrameworkCore"] = "10.0.11",
				["Microsoft.Extensions.Configuration.Abstractions"] = "10.0.11",
			},
			["LSCore.SortAndPage.Contracts"] = [],
			["LSCore.SortAndPage.Domain"] = [],
			["LSCore.Validation.Contracts"] = [],
			["LSCore.Validation.Domain"] = new()
			{
				["FluentValidation"] = "12.1.1",
				["Newtonsoft.Json"] = "13.0.4",
			},
		};

	[Fact]
	public void Every_publishable_project_declares_the_expected_NuGet_dependencies()
	{
		foreach (var project in RepoLayout.PackableProjects)
		{
			expectedDependencies.ShouldContainKey(
				project.Name,
				$"{project.Name} is a new package. Add its expected dependencies to "
					+ $"{nameof(expectedDependencies)}."
			);

			var actual = project.PackageReferences.OrderBy(p => p.Key, StringComparer.Ordinal);
			var expected = expectedDependencies[project.Name]
				.OrderBy(p => p.Key, StringComparer.Ordinal);

			actual.ShouldBe(
				expected,
				$"{project.RelativePath} declares different NuGet dependencies than expected. A new "
					+ "or bumped dependency ships to every consumer, so update the expectation in "
					+ "the same PR that changes the csproj."
			);
		}
	}

	[Fact]
	public void The_expectation_table_lists_no_project_that_no_longer_ships()
	{
		var packable = RepoLayout
			.PackableProjects.Select(p => p.Name)
			.ToHashSet(StringComparer.Ordinal);

		expectedDependencies
			.Keys.Where(name => !packable.Contains(name))
			.ShouldBeEmpty($"Stale entries in {nameof(expectedDependencies)}.");
	}

	[Fact]
	public void Every_NuGet_dependency_is_referenced_at_one_version_across_all_packages()
	{
		// Two packages pinning the same dependency to different versions is how a consumer ends up
		// silently unified onto whichever one NuGet picks.
		var inconsistent = RepoLayout
			.PackableProjects.SelectMany(p =>
				p.PackageReferences.Select(r => (Project: p.Name, r.Key, r.Value))
			)
			.GroupBy(r => r.Key, StringComparer.Ordinal)
			.Where(g => g.Select(r => r.Value).Distinct().Count() > 1)
			.Select(g =>
				$"{g.Key}: {string.Join(", ", g.Select(r => $"{r.Value} in {r.Project}"))}"
			)
			.ToArray();

		inconsistent.ShouldBeEmpty("The same dependency is pinned to different versions.");
	}

	[Fact]
	public void Microsoft_Extensions_packages_track_the_target_framework_major_version()
	{
		// Microsoft.Extensions.* and Microsoft.EntityFrameworkCore version in lockstep with the
		// runtime, so on net10.0 they belong on 10.x. The major is read off the target framework
		// rather than hardcoded, so the next retarget moves this assertion with it.
		// Microsoft.IdentityModel.* is a separate product line on its own 8.x track and is
		// deliberately not covered here.
		var expectedMajor = $"{RepoLayout.TargetFrameworkMajor}.";

		var offTrack = RepoLayout
			.PackableProjects.SelectMany(p =>
				p.PackageReferences.Select(r => (Project: p.Name, r.Key, r.Value))
			)
			.Where(r =>
				r.Key.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal)
				|| r.Key.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
			)
			.Where(r => !r.Value.StartsWith(expectedMajor, StringComparison.Ordinal))
			.Select(r => $"{r.Project} -> {r.Key} {r.Value}")
			.ToArray();

		offTrack.ShouldBeEmpty(
			$"Runtime-aligned Microsoft packages must stay on the {RepoLayout.TargetFramework} major."
		);
	}

	/// <summary>
	/// Dependencies pinned to a version predating the ASP.NET Core shared framework. Empty, and it
	/// stays that way: the last one was LSCore.Auth.Contracts pinning
	/// Microsoft.AspNetCore.Authentication 2.3.0, which was the source of the eight transitive
	/// advisories in issue #149 and is now a FrameworkReference on Microsoft.AspNetCore.App.
	/// </summary>
	private static readonly string[] knownPreSharedFrameworkPins = [];

	[Fact]
	public void Only_the_known_legacy_pin_predates_the_ASP_NET_Core_shared_framework()
	{
		var legacy = RepoLayout
			.PackableProjects.SelectMany(p =>
				p.PackageReferences.Select(r => (Project: p.Name, r.Key, r.Value))
			)
			.Where(r => r.Key.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal))
			.Where(r =>
				!r.Value.StartsWith($"{RepoLayout.TargetFrameworkMajor}.", StringComparison.Ordinal)
			)
			.Select(r => $"{r.Project} -> {r.Key} {r.Value}")
			.Order(StringComparer.Ordinal)
			.ToArray();

		legacy.ShouldBe(
			knownPreSharedFrameworkPins.Order(StringComparer.Ordinal),
			Case.Sensitive,
			$"ASP.NET Core packages come from the shared framework on {RepoLayout.TargetFramework}. "
				+ $"If a pin here has been removed, drop it from "
				+ $"{nameof(knownPreSharedFrameworkPins)} too."
		);
	}

	[Fact]
	public void No_package_depends_on_a_System_package_that_ships_in_the_shared_framework()
	{
		// These all shipped as standalone packages on .NET Framework and are now part of the
		// runtime. Referencing one on net10.0 adds a redundant dependency to every consumer and can
		// down-level a type that the framework already provides.
		string[] supersededBySharedFramework =
		[
			"System.Collections",
			"System.ComponentModel.Annotations",
			"System.Linq",
			"System.Linq.Expressions",
			"System.Memory",
			"System.Net.Http",
			"System.Runtime",
			"System.Text.Encoding",
			"System.Text.Json",
			"System.Text.RegularExpressions",
			"System.Threading.Tasks",
			"System.ValueTuple",
			"System.Xml.XDocument",
		];

		var superseded = RepoLayout
			.PackableProjects.SelectMany(p => p.PackageReferences.Select(r => (p.Name, r.Key)))
			.Where(r => supersededBySharedFramework.Contains(r.Key, StringComparer.Ordinal))
			.Select(r => $"{r.Name} -> {r.Key}")
			.ToArray();

		superseded.ShouldBeEmpty(
			$"These types come from the shared framework on {RepoLayout.TargetFramework}."
		);
	}

	[Fact]
	public void Every_project_that_uses_ASP_NET_Core_types_gets_them_from_the_shared_framework()
	{
		// A FrameworkReference is what keeps an ASP.NET Core dependency out of the restore graph.
		// Every DependencyInjection layer needs one; LSCore.Logging hooks into the host the same way.
		var expectedFrameworkReference = RepoLayout
			.PackableProjects.Where(p =>
				p.Name.EndsWith(".DependencyInjection", StringComparison.Ordinal)
				|| p.Name == "LSCore.Logging"
			)
			// LSCore.DependencyInjection is the generic-host helper package, not an ASP.NET Core one.
			.Where(p => p.Name != "LSCore.DependencyInjection")
			.ToArray();

		var missing = expectedFrameworkReference
			.Where(p => !p.FrameworkReferences.Contains("Microsoft.AspNetCore.App"))
			.Select(p => p.Name)
			.ToArray();

		missing.ShouldBeEmpty(
			"Reach ASP.NET Core through <FrameworkReference Include=\"Microsoft.AspNetCore.App\"/>, "
				+ "never through a PackageReference."
		);
	}
}
