using LSCore.Auth.Contracts;
using LSCore.Auth.Role.Contracts;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Auth.Role.Domain;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Role.Tests;

public class LSCoreAuthRoleRegistrationTests
{
	[Fact]
	public void AddLSCoreAuthRole_registers_the_repository_and_the_default_manager_as_scoped()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthRole<long, TestRole, FakeRoleRepository<long, TestRole>>();

		var repository = builder.Services.ShouldHaveSingleDescriptorFor(
			typeof(ILSCoreAuthRoleIdentityEntityRepository<long, TestRole>)
		);
		repository.ImplementationType.ShouldBe(typeof(FakeRoleRepository<long, TestRole>));
		repository.Lifetime.ShouldBe(ServiceLifetime.Scoped);

		var manager = builder.Services.ShouldHaveSingleDescriptorFor(
			typeof(ILSCoreAuthRoleManager<long, TestRole>)
		);
		manager.ImplementationType.ShouldBe(typeof(LSCoreAuthRoleManager<long, TestRole>));
		manager.Lifetime.ShouldBe(ServiceLifetime.Scoped);
	}

	[Fact]
	public void AddLSCoreAuthRole_with_a_custom_manager_registers_it_instead_of_the_default()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthRole<
			long,
			TestRole,
			AlwaysAllowRoleManager,
			FakeRoleRepository<long, TestRole>
		>();

		var manager = builder.Services.ShouldHaveSingleDescriptorFor(
			typeof(ILSCoreAuthRoleManager<long, TestRole>)
		);
		manager.ImplementationType.ShouldBe(typeof(AlwaysAllowRoleManager));
		manager.Lifetime.ShouldBe(ServiceLifetime.Scoped);

		builder
			.Services.ShouldHaveSingleDescriptorFor(
				typeof(ILSCoreAuthRoleIdentityEntityRepository<long, TestRole>)
			)
			.Lifetime.ShouldBe(ServiceLifetime.Scoped);
	}

	[Fact]
	public void AddLSCoreAuthRole_resolves_the_default_manager_over_the_registered_repository()
	{
		var builder = WebApplication.CreateBuilder();
		builder.AddLSCoreAuthRole<long, TestRole, FakeRoleRepository<long, TestRole>>();

		using var provider = builder.Services.BuildServiceProvider();
		using var scope = provider.CreateScope();

		scope
			.ServiceProvider.GetRequiredService<ILSCoreAuthRoleManager<long, TestRole>>()
			.ShouldBeOfType<LSCoreAuthRoleManager<long, TestRole>>();
	}

	/// <summary>
	/// The auth context is registered by <c>AddLSCoreAuthUserPass</c> alone, which is why adding
	/// role support without it leaves the middleware with nothing to resolve.
	/// </summary>
	[Fact]
	public void AddLSCoreAuthRole_does_not_register_the_auth_context()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthRole<long, TestRole, FakeRoleRepository<long, TestRole>>();

		builder
			.Services.Any(descriptor =>
				descriptor.ServiceType == typeof(LSCoreAuthContextEntity<long>)
			)
			.ShouldBeFalse();
	}

	[Fact]
	public void AddLSCoreAuthRole_for_two_enums_keeps_the_registrations_independent()
	{
		var builder = WebApplication.CreateBuilder();

		builder.AddLSCoreAuthRole<long, TestRole, FakeRoleRepository<long, TestRole>>();
		builder.AddLSCoreAuthRole<long, AuditRole, FakeRoleRepository<long, AuditRole>>();

		builder
			.Services.ShouldHaveSingleDescriptorFor(typeof(ILSCoreAuthRoleManager<long, TestRole>))
			.ImplementationType.ShouldBe(typeof(LSCoreAuthRoleManager<long, TestRole>));
		builder
			.Services.ShouldHaveSingleDescriptorFor(typeof(ILSCoreAuthRoleManager<long, AuditRole>))
			.ImplementationType.ShouldBe(typeof(LSCoreAuthRoleManager<long, AuditRole>));
	}

	/// <summary>
	/// One call to <c>UseLSCoreAuthRole</c> means one check per request, closed over the generic
	/// arguments it was given -- a second call adds a second, independent check.
	/// </summary>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task UseLSCoreAuthRole_adds_one_check_per_call(int registrations)
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();
		manager.IsInRole(Arg.Any<long>(), Arg.Any<TestRole[]>()).Returns(true);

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
			pipelineBuilder.Use(app => app.UseLSCoreAuthRole<long, TestRole>());

		await using var pipeline = await pipelineBuilder
			.MapGet("/guarded", metadata: AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		await pipeline.Client.GetAsync("/guarded", TestContext.Current.CancellationToken);

		manager.ReceivedCalls().Count().ShouldBe(registrations);
	}

	private sealed class AlwaysAllowRoleManager : ILSCoreAuthRoleManager<long, TestRole>
	{
		public bool IsInRole(long identifier, params TestRole[] role) => true;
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
