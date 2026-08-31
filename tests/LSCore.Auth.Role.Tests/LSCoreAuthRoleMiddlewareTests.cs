using System.Net;
using LSCore.Auth.Contracts;
using LSCore.Auth.Role.Contracts;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Auth.Role.Domain;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Role.Tests;

public class LSCoreAuthRoleMiddlewareTests
{
	private const long UserId = 42;

	[Fact]
	public async Task Middleware_without_a_role_attribute_passes_through_without_resolving_anything()
	{
		var contextResolutions = 0;

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped(_ =>
				{
					contextResolutions++;
					return new LSCoreAuthContextEntity<long>();
				});
				services.AddScoped<ILSCoreAuthRoleManager<long, TestRole>, ThrowingRoleManager>();
			})
			.UseRouting()
			.Use(app => app.UseLSCoreAuthRole<long, TestRole>())
			.MapGet("/open")
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.GetAsync(
			"/open",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		contextResolutions.ShouldBe(0);
	}

	/// <summary>
	/// A key-authenticated request skips the role check outright: an API key is all the
	/// authorization a guarded endpoint asks for, whatever roles the attribute names. This is
	/// deliberate, and it is the single most consequential behaviour in the module.
	/// </summary>
	[Fact]
	public async Task Middleware_lets_a_key_authenticated_request_through_without_checking_roles()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();

		await using var pipeline = await StartAsync(
			manager,
			context => context.Type = LSCoreAuthEntityType.Key,
			AuthEndpointMetadata.Role(TestRole.Admin)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe(
			"ok"
		);
		manager.ReceivedCalls().ShouldBeEmpty();
	}

	[Fact]
	public async Task Middleware_returns_401_when_the_request_is_not_authenticated()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();

		await using var pipeline = await StartAsync(
			manager,
			seed: null,
			AuthEndpointMetadata.Role(TestRole.Admin)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		manager.ReceivedCalls().ShouldBeEmpty();
	}

	/// <summary>
	/// A context whose type was set but whose identifier never was is not authenticated, even
	/// though the identifier is a value type and so is never null. Without that distinction the
	/// middleware would check the role of entity <c>0</c>.
	/// </summary>
	[Fact]
	public async Task Middleware_returns_401_when_the_identifier_was_never_assigned()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();

		await using var pipeline = await StartAsync(
			manager,
			context => context.Type = LSCoreAuthEntityType.User,
			AuthEndpointMetadata.Role(TestRole.Admin)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
		manager.ReceivedCalls().ShouldBeEmpty();
	}

	[Fact]
	public async Task Middleware_checks_the_default_identifier_when_it_is_assigned_explicitly()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();
		manager.IsInRole(Arg.Any<long>(), Arg.Any<TestRole[]>()).Returns(true);

		await using var pipeline = await StartAsync(
			manager,
			context =>
			{
				context.Type = LSCoreAuthEntityType.User;
				context.Identifier = 0;
			},
			AuthEndpointMetadata.Role(TestRole.Admin)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		ShouldHaveCheckedOnce(manager, 0, TestRole.Admin);
	}

	[Fact]
	public async Task Middleware_returns_403_when_the_entity_is_not_in_the_role()
	{
		await using var pipeline = await StartWithRepositoryAsync(
			new FakeRoleRepository<long, TestRole>().With(UserId, TestRole.User),
			AuthEndpointMetadata.Role(TestRole.Admin)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Middleware_calls_next_when_the_entity_is_in_the_role()
	{
		await using var pipeline = await StartWithRepositoryAsync(
			new FakeRoleRepository<long, TestRole>().With(UserId, TestRole.Admin),
			AuthEndpointMetadata.Role(TestRole.Manager, TestRole.Admin)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBe(
			"ok"
		);
	}

	[Fact]
	public async Task Middleware_passes_the_attribute_roles_to_the_manager()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();
		manager.IsInRole(Arg.Any<long>(), Arg.Any<TestRole[]>()).Returns(true);

		await using var pipeline = await StartAsync(
			manager,
			Authenticated,
			AuthEndpointMetadata.Role(TestRole.Manager, TestRole.Admin)
		);

		await pipeline.Client.GetAsync("/guarded", TestContext.Current.CancellationToken);

		ShouldHaveCheckedOnce(manager, UserId, TestRole.Manager, TestRole.Admin);
	}

	/// <summary>
	/// An endpoint marked with an empty role attribute reaches the manager with an empty array,
	/// which fails closed -- so the endpoint is denied to every authenticated entity.
	/// </summary>
	[Fact]
	public async Task Middleware_returns_403_for_an_endpoint_marked_with_no_roles()
	{
		await using var pipeline = await StartWithRepositoryAsync(
			new FakeRoleRepository<long, TestRole>().With(UserId, TestRole.Admin),
			new LSCoreAuthRoleAttribute<TestRole>()
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Middleware_ignores_a_role_attribute_closed_over_a_different_enum()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();

		await using var pipeline = await StartAsync(
			manager,
			Authenticated,
			AuthEndpointMetadata.Role(AuditRole.Auditor)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		manager.ReceivedCalls().ShouldBeEmpty();
	}

	/// <summary>
	/// Registered before routing the middleware sees a null endpoint, so it finds no attribute and
	/// the endpoint is silently unguarded.
	/// </summary>
	[Fact]
	public async Task Middleware_registered_before_routing_leaves_the_endpoint_unguarded()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped<LSCoreAuthContextEntity<long>>();
				services.AddSingleton(manager);
			})
			.Use(app => app.UseLSCoreAuthRole<long, TestRole>())
			.UseRouting()
			.MapGet("/guarded", metadata: AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		manager.ReceivedCalls().ShouldBeEmpty();
	}

	/// <summary>
	/// Only <c>AddLSCoreAuthUserPass</c> registers <c>LSCoreAuthContextEntity&lt;T&gt;</c>, so
	/// adding role support without it turns every guarded endpoint into a 500.
	/// </summary>
	[Fact]
	public async Task Middleware_fails_with_500_when_the_auth_context_is_not_registered()
	{
		var manager = Substitute.For<ILSCoreAuthRoleManager<long, TestRole>>();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services => services.AddSingleton(manager))
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthRole<long, TestRole>())
			.MapGet("/guarded", metadata: AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}

	[Fact]
	public async Task Middleware_throws_InvalidOperationException_when_the_auth_context_is_not_registered()
	{
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.UseRouting()
			.Use(app => app.UseLSCoreAuthRole<long, TestRole>())
			.MapGet("/guarded", metadata: AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
			pipeline.Client.GetAsync("/guarded", TestContext.Current.CancellationToken)
		);

		exception.Message.ShouldContain(nameof(LSCoreAuthContextEntity<long>));
	}

	[Fact]
	public async Task Middleware_throws_InvalidOperationException_when_the_manager_is_not_registered()
	{
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services => services.AddScoped<LSCoreAuthContextEntity<long>>())
			.UseRouting()
			.Use(
				async (context, next) =>
				{
					Authenticated(
						context.RequestServices.GetRequiredService<LSCoreAuthContextEntity<long>>()
					);
					await next(context);
				}
			)
			.Use(app => app.UseLSCoreAuthRole<long, TestRole>())
			.MapGet("/guarded", metadata: AuthEndpointMetadata.Role(TestRole.Admin))
			.UseEndpoints()
			.StartAsync();

		var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
			pipeline.Client.GetAsync("/guarded", TestContext.Current.CancellationToken)
		);

		exception.Message.ShouldContain("ILSCoreAuthRoleManager");
	}

	private static void ShouldHaveCheckedOnce(
		ILSCoreAuthRoleManager<long, TestRole> manager,
		long identifier,
		params TestRole[] roles
	)
	{
		var arguments = manager.ReceivedCalls().ShouldHaveSingleItem().GetArguments();

		arguments[0].ShouldBe(identifier);
		arguments[1].ShouldBe(roles);
	}

	private static void Authenticated(LSCoreAuthContextEntity<long> context)
	{
		context.Type = LSCoreAuthEntityType.User;
		context.Identifier = UserId;
	}

	private static Task<TestPipeline> StartAsync<TRole>(
		ILSCoreAuthRoleManager<long, TRole> manager,
		Action<LSCoreAuthContextEntity<long>>? seed,
		params object[] metadata
	)
		where TRole : Enum =>
		StartAsync(services => services.AddSingleton(manager), seed, metadata);

	private static Task<TestPipeline> StartWithRepositoryAsync(
		FakeRoleRepository<long, TestRole> repository,
		params object[] metadata
	) =>
		StartAsync(
			services =>
			{
				services.AddSingleton<ILSCoreAuthRoleIdentityEntityRepository<long, TestRole>>(
					repository
				);
				services.AddScoped<
					ILSCoreAuthRoleManager<long, TestRole>,
					LSCoreAuthRoleManager<long, TestRole>
				>();
			},
			Authenticated,
			metadata
		);

	private static Task<TestPipeline> StartAsync(
		Action<IServiceCollection> configureServices,
		Action<LSCoreAuthContextEntity<long>>? seed,
		params object[] metadata
	) =>
		new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped<LSCoreAuthContextEntity<long>>();
				configureServices(services);
			})
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(
				async (context, next) =>
				{
					seed?.Invoke(
						context.RequestServices.GetRequiredService<LSCoreAuthContextEntity<long>>()
					);
					await next(context);
				}
			)
			.Use(app => app.UseLSCoreAuthRole<long, TestRole>())
			.MapGet("/guarded", metadata: metadata)
			.UseEndpoints()
			.StartAsync();

	/// <summary>A manager that must never be reached, for the short-circuit paths.</summary>
	private sealed class ThrowingRoleManager : ILSCoreAuthRoleManager<long, TestRole>
	{
		public bool IsInRole(long identifier, params TestRole[] role) =>
			throw new InvalidOperationException("The role manager should not have been resolved.");
	}
}
