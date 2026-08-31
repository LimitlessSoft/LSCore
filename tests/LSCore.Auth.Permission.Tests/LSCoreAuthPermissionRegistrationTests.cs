using LSCore.Auth.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Permission.Domain;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Permission.Tests;

public class LSCoreAuthPermissionRegistrationTests
{
	[Fact]
	public void AddLSCoreAuthPermission_registers_the_repository_and_the_default_manager_as_scoped()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthPermission<
			long,
			TestPermission,
			FakePermissionRepository<long, TestPermission>
		>();

		var repository = builder.Services.ShouldHaveSingleDescriptorFor(
			typeof(ILSCoreAuthPermissionIdentityEntityRepository<long, TestPermission>)
		);
		repository.ImplementationType.ShouldBe(
			typeof(FakePermissionRepository<long, TestPermission>)
		);
		repository.Lifetime.ShouldBe(ServiceLifetime.Scoped);

		var manager = builder.Services.ShouldHaveSingleDescriptorFor(
			typeof(ILSCoreAuthPermissionManager<long, TestPermission>)
		);
		manager.ImplementationType.ShouldBe(
			typeof(LSCoreAuthPermissionManager<long, TestPermission>)
		);
		manager.Lifetime.ShouldBe(ServiceLifetime.Scoped);
	}

	[Fact]
	public void AddLSCoreAuthPermission_with_a_custom_manager_registers_it_instead_of_the_default()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthPermission<
			long,
			TestPermission,
			AlwaysAllowPermissionManager,
			FakePermissionRepository<long, TestPermission>
		>();

		var manager = builder.Services.ShouldHaveSingleDescriptorFor(
			typeof(ILSCoreAuthPermissionManager<long, TestPermission>)
		);
		manager.ImplementationType.ShouldBe(typeof(AlwaysAllowPermissionManager));
		manager.Lifetime.ShouldBe(ServiceLifetime.Scoped);

		builder
			.Services.ShouldHaveSingleDescriptorFor(
				typeof(ILSCoreAuthPermissionIdentityEntityRepository<long, TestPermission>)
			)
			.Lifetime.ShouldBe(ServiceLifetime.Scoped);
	}

	[Fact]
	public void AddLSCoreAuthPermission_resolves_the_default_manager_over_the_registered_repository()
	{
		var builder = WebApplication.CreateBuilder();
		builder.AddLSCoreAuthPermission<
			long,
			TestPermission,
			FakePermissionRepository<long, TestPermission>
		>();

		using var provider = builder.Services.BuildServiceProvider();
		using var scope = provider.CreateScope();

		scope
			.ServiceProvider.GetRequiredService<
				ILSCoreAuthPermissionManager<long, TestPermission>
			>()
			.ShouldBeOfType<LSCoreAuthPermissionManager<long, TestPermission>>();
	}

	/// <summary>
	/// The auth context is registered by <c>AddLSCoreAuthUserPass</c> alone, which is why adding
	/// permission support without it leaves the middleware with nothing to resolve.
	/// </summary>
	[Fact]
	public void AddLSCoreAuthPermission_does_not_register_the_auth_context()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthPermission<
			long,
			TestPermission,
			FakePermissionRepository<long, TestPermission>
		>();

		builder
			.Services.Any(descriptor =>
				descriptor.ServiceType == typeof(LSCoreAuthContextEntity<long>)
			)
			.ShouldBeFalse();
	}

	[Fact]
	public void AddLSCoreAuthPermission_for_two_enums_keeps_the_registrations_independent()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthPermission<
			long,
			TestPermission,
			FakePermissionRepository<long, TestPermission>
		>();
		builder.AddLSCoreAuthPermission<
			long,
			BillingPermission,
			FakePermissionRepository<long, BillingPermission>
		>();

		builder
			.Services.ShouldHaveSingleDescriptorFor(
				typeof(ILSCoreAuthPermissionManager<long, TestPermission>)
			)
			.ImplementationType.ShouldBe(typeof(LSCoreAuthPermissionManager<long, TestPermission>));
		builder
			.Services.ShouldHaveSingleDescriptorFor(
				typeof(ILSCoreAuthPermissionManager<long, BillingPermission>)
			)
			.ImplementationType.ShouldBe(
				typeof(LSCoreAuthPermissionManager<long, BillingPermission>)
			);
	}

	/// <summary>
	/// One call to <c>UseLSCoreAuthPermission</c> means one check per request, closed over the
	/// generic arguments it was given -- a second call adds a second, independent check.
	/// </summary>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task UseLSCoreAuthPermission_adds_one_check_per_call(int registrations)
	{
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();
		manager
			.HasPermission(Arg.Any<long>(), Arg.Any<bool>(), Arg.Any<TestPermission[]>())
			.Returns(true);

		var pipelineBuilder = new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped(_ => new LSCoreAuthContextEntity<long>
				{
					Type = LSCoreAuthEntityType.User,
					Identifier = 1,
				});
				services.AddSingleton(manager);
			})
			.UseRouting();

		for (var i = 0; i < registrations; i++)
			pipelineBuilder.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>());

		await using var pipeline = await pipelineBuilder
			.MapGet(
				"/guarded",
				metadata: AuthEndpointMetadata.Permission(true, TestPermission.Read)
			)
			.UseEndpoints()
			.StartAsync();

		await pipeline.Client.GetAsync("/guarded", TestContext.Current.CancellationToken);

		manager.ReceivedCalls().Count().ShouldBe(registrations);
	}

	private sealed class AlwaysAllowPermissionManager
		: ILSCoreAuthPermissionManager<long, TestPermission>
	{
		public bool HasPermission(
			long identifier,
			bool requireAll,
			params TestPermission[] permissions
		) => true;
	}
}

internal static class ServiceCollectionAssertions
{
	/// <summary>Asserts exactly one descriptor is registered for the service type and returns it.</summary>
	public static ServiceDescriptor ShouldHaveSingleDescriptorFor(
		this IServiceCollection services,
		Type serviceType
	) => services.Where(descriptor => descriptor.ServiceType == serviceType).ShouldHaveSingleItem();
}
