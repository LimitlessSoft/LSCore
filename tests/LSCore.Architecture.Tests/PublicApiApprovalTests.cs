using System.Runtime.CompilerServices;
using PublicApiGenerator;
using Xunit;
using static VerifyXunit.Verifier;

namespace LSCore.Architecture.Tests;

/// <summary>
/// One snapshot of the public surface per published package, checked in under ApprovedApi/.
///
/// LSCore publishes all 28 packages on a single version the moment something merges to main, with
/// no manual gate, so a public type that changes shape reaches every consumer at once. These tests
/// turn "is this breaking?" from a judgement call into a diff: an intentional API change shows up
/// as a change to the approved file in the same pull request, where a reviewer can see it.
/// </summary>
public class PublicApiApprovalTests
{
	[Fact]
	public Task LSCore_ApiClient_Rest() => VerifyPublicApi("LSCore.ApiClient.Rest");

	[Fact]
	public Task LSCore_ApiClient_Rest_DependencyInjection() =>
		VerifyPublicApi("LSCore.ApiClient.Rest.DependencyInjection");

	[Fact]
	public Task LSCore_Auth_Contracts() => VerifyPublicApi("LSCore.Auth.Contracts");

	[Fact]
	public Task LSCore_Auth_Key_Contracts() => VerifyPublicApi("LSCore.Auth.Key.Contracts");

	[Fact]
	public Task LSCore_Auth_Key_DependencyInjection() =>
		VerifyPublicApi("LSCore.Auth.Key.DependencyInjection");

	[Fact]
	public Task LSCore_Auth_Permission_Contracts() =>
		VerifyPublicApi("LSCore.Auth.Permission.Contracts");

	[Fact]
	public Task LSCore_Auth_Permission_DependencyInjection() =>
		VerifyPublicApi("LSCore.Auth.Permission.DependencyInjection");

	[Fact]
	public Task LSCore_Auth_Permission_Domain() => VerifyPublicApi("LSCore.Auth.Permission.Domain");

	[Fact]
	public Task LSCore_Auth_Role_Contracts() => VerifyPublicApi("LSCore.Auth.Role.Contracts");

	[Fact]
	public Task LSCore_Auth_Role_DependencyInjection() =>
		VerifyPublicApi("LSCore.Auth.Role.DependencyInjection");

	[Fact]
	public Task LSCore_Auth_Role_Domain() => VerifyPublicApi("LSCore.Auth.Role.Domain");

	[Fact]
	public Task LSCore_Auth_UserPass_Contracts() =>
		VerifyPublicApi("LSCore.Auth.UserPass.Contracts");

	[Fact]
	public Task LSCore_Auth_UserPass_DependencyInjection() =>
		VerifyPublicApi("LSCore.Auth.UserPass.DependencyInjection");

	[Fact]
	public Task LSCore_Auth_UserPass_Domain() => VerifyPublicApi("LSCore.Auth.UserPass.Domain");

	[Fact]
	public Task LSCore_Common_Contracts() => VerifyPublicApi("LSCore.Common.Contracts");

	[Fact]
	public Task LSCore_Common_Extensions() => VerifyPublicApi("LSCore.Common.Extensions");

	[Fact]
	public Task LSCore_DependencyInjection() => VerifyPublicApi("LSCore.DependencyInjection");

	[Fact]
	public Task LSCore_Exceptions() => VerifyPublicApi("LSCore.Exceptions");

	[Fact]
	public Task LSCore_Exceptions_DependencyInjection() =>
		VerifyPublicApi("LSCore.Exceptions.DependencyInjection");

	[Fact]
	public Task LSCore_Logging() => VerifyPublicApi("LSCore.Logging");

	[Fact]
	public Task LSCore_Mapper_Contracts() => VerifyPublicApi("LSCore.Mapper.Contracts");

	[Fact]
	public Task LSCore_Mapper_Domain() => VerifyPublicApi("LSCore.Mapper.Domain");

	[Fact]
	public Task LSCore_Repository() => VerifyPublicApi("LSCore.Repository");

	[Fact]
	public Task LSCore_Repository_Contracts() => VerifyPublicApi("LSCore.Repository.Contracts");

	[Fact]
	public Task LSCore_SortAndPage_Contracts() => VerifyPublicApi("LSCore.SortAndPage.Contracts");

	[Fact]
	public Task LSCore_SortAndPage_Domain() => VerifyPublicApi("LSCore.SortAndPage.Domain");

	[Fact]
	public Task LSCore_Validation_Contracts() => VerifyPublicApi("LSCore.Validation.Contracts");

	[Fact]
	public Task LSCore_Validation_Domain() => VerifyPublicApi("LSCore.Validation.Domain");

	[Fact]
	public void Every_published_package_has_an_approval_test()
	{
		// A new package with no snapshot is the failure mode this suite exists to prevent, and it
		// would otherwise pass silently.
		var covered = typeof(PublicApiApprovalTests)
			.GetMethods()
			.Where(m => m.GetCustomAttributes(typeof(FactAttribute), false).Length > 0)
			.Select(m => m.Name.Replace('_', '.'))
			.ToHashSet(StringComparer.Ordinal);

		var uncovered = ShippedAssemblies.Names.Where(n => !covered.Contains(n)).ToArray();

		Assert.True(
			uncovered.Length == 0,
			"These packages ship with no approved public API snapshot: "
				+ string.Join(", ", uncovered)
				+ ". Add a [Fact] to PublicApiApprovalTests and check in the .verified.txt it produces."
		);
	}

	private static readonly ApiGeneratorOptions options = new()
	{
		// Assembly-level attributes carry the version and the build configuration, which would make
		// every snapshot churn on each release without the public surface having changed at all.
		ExcludeAttributes =
		[
			"System.Reflection.AssemblyVersionAttribute",
			"System.Reflection.AssemblyFileVersionAttribute",
			"System.Reflection.AssemblyInformationalVersionAttribute",
			"System.Reflection.AssemblyMetadataAttribute",
			"System.Reflection.AssemblyConfigurationAttribute",
			"System.Reflection.AssemblyCompanyAttribute",
			"System.Reflection.AssemblyProductAttribute",
			"System.Reflection.AssemblyTitleAttribute",
			"System.Reflection.AssemblyDescriptionAttribute",
			"System.Runtime.Versioning.TargetFrameworkAttribute",
		],
	};

	private static async Task VerifyPublicApi(
		string assemblyName,
		[CallerFilePath] string sourceFile = ""
	)
	{
		var api = ShippedAssemblies.Named(assemblyName).GeneratePublicApi(options);

		var settings = new VerifySettings();
		settings.UseDirectory("ApprovedApi");
		settings.UseFileName(assemblyName);

		try
		{
			await Verify(api, settings, sourceFile);
		}
		catch (Exception exception)
		{
			throw new PublicApiChangedException(assemblyName, exception);
		}
	}
}

/// <summary>
/// Wraps the raw snapshot mismatch with what to actually do about it, because the first person to
/// hit this will be someone who changed a public type without meaning to.
/// </summary>
public class PublicApiChangedException(string assemblyName, Exception inner)
	: Exception(
		$"""
		The public API of {assemblyName} no longer matches its approved snapshot.

		If the change was NOT intended, revert it: every LSCore package publishes to NuGet on merge
		to main, so this would reach consumers immediately.

		If the change WAS intended, copy
		    tests/LSCore.Architecture.Tests/ApprovedApi/{assemblyName}.received.txt
		over
		    tests/LSCore.Architecture.Tests/ApprovedApi/{assemblyName}.verified.txt
		and commit it in this same pull request, so the API change is reviewable in the diff.

		{inner.Message}
		""",
		inner
	);
