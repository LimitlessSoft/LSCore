using System.Net;
using LSCore.Auth.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Role.Contracts;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Permission.Tests;

/// <summary>
/// An endpoint guarded by a role attribute and a permission attribute at once, with both
/// middlewares in the pipeline. The two modules know nothing about each other, so what a consumer
/// actually gets is whichever check the pipeline reaches first.
/// </summary>
public class PermissionAndRoleInteractionTests
{
	private const long UserId = 11;

	[Fact]
	public async Task Both_middlewares_run_when_the_entity_satisfies_both_attributes()
	{
		var (permissionManager, roleManager) = Managers(hasPermission: true, isInRole: true);

		await using var pipeline = await StartAsync(
			permissionManager,
			roleManager,
			roleFirst: true
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		permissionManager.ReceivedCalls().ShouldHaveSingleItem();
		roleManager.ReceivedCalls().ShouldHaveSingleItem();
	}

	[Fact]
	public async Task Role_failure_wins_when_the_role_middleware_runs_first()
	{
		var (permissionManager, roleManager) = Managers(hasPermission: true, isInRole: false);

		await using var pipeline = await StartAsync(
			permissionManager,
			roleManager,
			roleFirst: true
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
		permissionManager.ReceivedCalls().ShouldBeEmpty();
	}

	[Fact]
	public async Task Permission_failure_wins_when_the_permission_middleware_runs_first()
	{
		var (permissionManager, roleManager) = Managers(hasPermission: false, isInRole: false);

		await using var pipeline = await StartAsync(
			permissionManager,
			roleManager,
			roleFirst: false
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
		roleManager.ReceivedCalls().ShouldBeEmpty();
	}

	[Fact]
	public async Task Permission_failure_is_still_a_403_when_the_role_check_passed()
	{
		var (permissionManager, roleManager) = Managers(hasPermission: false, isInRole: true);

		await using var pipeline = await StartAsync(
			permissionManager,
			roleManager,
			roleFirst: true
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
		roleManager.ReceivedCalls().ShouldHaveSingleItem();
		permissionManager.ReceivedCalls().ShouldHaveSingleItem();
	}

	/// <summary>
	/// A key-authenticated request skips both checks, so neither the role nor the permission
	/// attribute constrains it.
	/// </summary>
	[Fact]
	public async Task A_key_authenticated_request_skips_both_checks()
	{
		var (permissionManager, roleManager) = Managers(hasPermission: false, isInRole: false);

		await using var pipeline = await StartAsync(
			permissionManager,
			roleManager,
			roleFirst: true,
			entityType: LSCoreAuthEntityType.Key
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		permissionManager.ReceivedCalls().ShouldBeEmpty();
		roleManager.ReceivedCalls().ShouldBeEmpty();
	}

	private static (
		ILSCoreAuthPermissionManager<long, TestPermission> Permission,
		ILSCoreAuthRoleManager<long, TestRole> Role
	) Managers(bool hasPermission, bool isInRole)
	{
		var permissionManager = Substitute.For<
			ILSCoreAuthPermissionManager<long, TestPermission>
		>();
		permissionManager
			.HasPermission(Arg.Any<long>(), Arg.Any<bool>(), Arg.Any<TestPermission[]>())
			.Returns(hasPermission);

		var roleManager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();
		roleManager.IsInRole(Arg.Any<long>(), Arg.Any<TestRole[]>()).Returns(isInRole);

		return (permissionManager, roleManager);
	}

	private static Task<TestPipeline> StartAsync(
		ILSCoreAuthPermissionManager<long, TestPermission> permissionManager,
		ILSCoreAuthRoleManager<long, TestRole> roleManager,
		bool roleFirst,
		LSCoreAuthEntityType entityType = LSCoreAuthEntityType.User
	)
	{
		var builder = new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped(_ => new LSCoreAuthContextEntity<long>
				{
					Type = entityType,
					Identifier = UserId,
				});
				services.AddSingleton(permissionManager);
				services.AddSingleton(roleManager);
			})
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting();

		if (roleFirst)
			builder
				.Use(app => app.UseLSCoreAuthRole<long, TestRole>())
				.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>());
		else
			builder
				.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>())
				.Use(app => app.UseLSCoreAuthRole<long, TestRole>());

		return builder
			.MapGet(
				"/guarded",
				metadata:
				[
					AuthEndpointMetadata.Role(TestRole.Admin),
					AuthEndpointMetadata.Permission(true, TestPermission.Delete),
				]
			)
			.UseEndpoints()
			.StartAsync();
	}
}
