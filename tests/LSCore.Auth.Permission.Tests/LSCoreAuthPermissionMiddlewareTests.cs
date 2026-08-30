using System.Net;
using LSCore.Auth.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Permission.Domain;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Permission.Tests;

public class LSCoreAuthPermissionMiddlewareTests
{
	private const long UserId = 42;

	[Fact]
	public async Task Middleware_without_a_permission_attribute_passes_through_without_resolving_anything()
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
				services.AddScoped<
					ILSCoreAuthPermissionManager<long, TestPermission>,
					ThrowingPermissionManager
				>();
			})
			.UseRouting()
			.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>())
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
	/// A key-authenticated request skips the permission check outright: an API key is all the
	/// authorization a guarded endpoint asks for, no matter which permissions the attribute names.
	/// This is deliberate, and it is the single most consequential behaviour in the module.
	/// </summary>
	[Fact]
	public async Task Middleware_lets_a_key_authenticated_request_through_without_checking_permissions()
	{
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();

		await using var pipeline = await StartAsync(
			manager,
			context => context.Type = LSCoreAuthEntityType.Key,
			AuthEndpointMetadata.Permission(true, TestPermission.Admin)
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
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();

		await using var pipeline = await StartAsync(
			manager,
			seed: null,
			AuthEndpointMetadata.Permission(true, TestPermission.Read)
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
	/// middleware would check permissions for entity <c>0</c>.
	/// </summary>
	[Fact]
	public async Task Middleware_returns_401_when_the_identifier_was_never_assigned()
	{
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();

		await using var pipeline = await StartAsync(
			manager,
			context => context.Type = LSCoreAuthEntityType.User,
			AuthEndpointMetadata.Permission(true, TestPermission.Read)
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
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();
		manager
			.HasPermission(Arg.Any<long>(), Arg.Any<bool>(), Arg.Any<TestPermission[]>())
			.Returns(true);

		await using var pipeline = await StartAsync(
			manager,
			context =>
			{
				context.Type = LSCoreAuthEntityType.User;
				context.Identifier = 0;
			},
			AuthEndpointMetadata.Permission(true, TestPermission.Read)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);
		ShouldHaveCheckedOnce(manager, 0, true, TestPermission.Read);
	}

	[Fact]
	public async Task Middleware_returns_403_when_the_entity_lacks_the_permission()
	{
		await using var pipeline = await StartWithRepositoryAsync(
			new FakePermissionRepository<long, TestPermission>().With(UserId, TestPermission.Read),
			AuthEndpointMetadata.Permission(true, TestPermission.Admin)
		);

		var response = await pipeline.Client.GetAsync(
			"/guarded",
			TestContext.Current.CancellationToken
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	[Fact]
	public async Task Middleware_calls_next_when_the_entity_holds_the_permission()
	{
		await using var pipeline = await StartWithRepositoryAsync(
			new FakePermissionRepository<long, TestPermission>().With(UserId, TestPermission.Admin),
			AuthEndpointMetadata.Permission(true, TestPermission.Admin)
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

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Middleware_passes_the_attribute_permissions_and_requireAll_to_the_manager(
		bool requireAll
	)
	{
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();
		manager
			.HasPermission(Arg.Any<long>(), Arg.Any<bool>(), Arg.Any<TestPermission[]>())
			.Returns(true);

		await using var pipeline = await StartAsync(
			manager,
			Authenticated,
			AuthEndpointMetadata.Permission(requireAll, TestPermission.Write, TestPermission.Delete)
		);

		await pipeline.Client.GetAsync("/guarded", TestContext.Current.CancellationToken);

		ShouldHaveCheckedOnce(
			manager,
			UserId,
			requireAll,
			TestPermission.Write,
			TestPermission.Delete
		);
	}

	[Fact]
	public async Task Middleware_ignores_a_permission_attribute_closed_over_a_different_enum()
	{
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();

		await using var pipeline = await StartAsync(
			manager,
			Authenticated,
			AuthEndpointMetadata.Permission(true, BillingPermission.IssueRefund)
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
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped<LSCoreAuthContextEntity<long>>();
				services.AddSingleton(manager);
			})
			.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>())
			.UseRouting()
			.MapGet(
				"/guarded",
				metadata: AuthEndpointMetadata.Permission(true, TestPermission.Admin)
			)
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
	/// adding permission support without it turns every guarded endpoint into a 500.
	/// </summary>
	[Fact]
	public async Task Middleware_fails_with_500_when_the_auth_context_is_not_registered()
	{
		var manager = Substitute.For<ILSCoreAuthPermissionManager<long, TestPermission>>();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services => services.AddSingleton(manager))
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>())
			.MapGet(
				"/guarded",
				metadata: AuthEndpointMetadata.Permission(true, TestPermission.Read)
			)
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
			.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>())
			.MapGet(
				"/guarded",
				metadata: AuthEndpointMetadata.Permission(true, TestPermission.Read)
			)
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
			.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>())
			.MapGet(
				"/guarded",
				metadata: AuthEndpointMetadata.Permission(true, TestPermission.Read)
			)
			.UseEndpoints()
			.StartAsync();

		var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
			pipeline.Client.GetAsync("/guarded", TestContext.Current.CancellationToken)
		);

		exception.Message.ShouldContain("ILSCoreAuthPermissionManager");
	}

	private static void ShouldHaveCheckedOnce(
		ILSCoreAuthPermissionManager<long, TestPermission> manager,
		long identifier,
		bool requireAll,
		params TestPermission[] permissions
	)
	{
		var arguments = manager.ReceivedCalls().ShouldHaveSingleItem().GetArguments();

		arguments[0].ShouldBe(identifier);
		arguments[1].ShouldBe(requireAll);
		arguments[2].ShouldBe(permissions);
	}

	private static void Authenticated(LSCoreAuthContextEntity<long> context)
	{
		context.Type = LSCoreAuthEntityType.User;
		context.Identifier = UserId;
	}

	private static Task<TestPipeline> StartAsync<TPermission>(
		ILSCoreAuthPermissionManager<long, TPermission> manager,
		Action<LSCoreAuthContextEntity<long>>? seed,
		params object[] metadata
	)
		where TPermission : Enum =>
		StartAsync(services => services.AddSingleton(manager), seed, metadata);

	private static Task<TestPipeline> StartWithRepositoryAsync(
		FakePermissionRepository<long, TestPermission> repository,
		params object[] metadata
	) =>
		StartAsync(
			services =>
			{
				services.AddSingleton<
					ILSCoreAuthPermissionIdentityEntityRepository<long, TestPermission>
				>(repository);
				services.AddScoped<
					ILSCoreAuthPermissionManager<long, TestPermission>,
					LSCoreAuthPermissionManager<long, TestPermission>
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
			.Use(app => app.UseLSCoreAuthPermission<long, TestPermission>())
			.MapGet("/guarded", metadata: metadata)
			.UseEndpoints()
			.StartAsync();

	/// <summary>A manager that must never be reached, for the short-circuit paths.</summary>
	private sealed class ThrowingPermissionManager
		: ILSCoreAuthPermissionManager<long, TestPermission>
	{
		public bool HasPermission(
			long identifier,
			bool requireAll,
			params TestPermission[] permissions
		) =>
			throw new InvalidOperationException(
				"The permission manager should not have been resolved."
			);
	}
}
