using System.Collections.Concurrent;
using System.Net;
using System.Security.Claims;
using LSCore.Auth.Contracts;
using LSCore.Auth.Contracts.Constants;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.Permission.Domain;
using LSCore.Auth.Role.Contracts;
using LSCore.Auth.Role.DependencyInjection;
using LSCore.Auth.Role.Domain;
using LSCore.Auth.UserPass.Contracts;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// The whole auth chain -- userpass, then role, then permission -- under a burst of overlapping
/// requests for different users.
///
/// <para>
/// <c>LSCoreAuthContextEntity&lt;T&gt;</c> is registered scoped and resolved out of
/// <c>context.RequestServices</c> by each middleware, so every request should get its own. It is a
/// mutable object written by one middleware and read by the next two, which is the shape a
/// singleton registration or a captured field would turn into one user being authorized as
/// another. A single request proves nothing about that; overlapping ones do.
/// </para>
/// </summary>
public class AuthPipelineConcurrencyTests
{
	private const int Requests = 64;

	/// <summary>
	/// Every response carries the identifier its own request authenticated as, and every request
	/// saw a context object of its own.
	/// </summary>
	[Fact]
	public async Task Overlapping_requests_never_read_another_requests_auth_context()
	{
		var contexts = new ConcurrentBag<LSCoreAuthContextEntity<long>>();

		await using var pipeline = await BuildAsync(async context =>
		{
			var entity = context.RequestServices.GetRequiredService<
				LSCoreAuthContextEntity<long>
			>();
			contexts.Add(entity);
			// Hold the scope open so the requests genuinely overlap rather than queueing up.
			await Task.Delay(10);
			await context.Response.WriteAsync(entity.Identifier.ToString());
		});

		var bodies = await Task.WhenAll(
			Enumerable.Range(1, Requests).Select(id => SendAsync(pipeline, id))
		);

		bodies.Order().ShouldBe(Enumerable.Range(1, Requests).Select(id => id.ToString()).Order());
		contexts.Count.ShouldBe(Requests);
		contexts
			.Cast<object>()
			.Distinct(ReferenceEqualityComparer.Instance)
			.Count()
			.ShouldBe(Requests);
	}

	/// <summary>
	/// The same burst against a guarded endpoint: identifiers below the halfway mark hold the
	/// permission and the role, the rest hold neither. Cross-talk between two concurrent requests
	/// would show up as an allowed request being forbidden or, worse, the other way round.
	/// </summary>
	[Fact]
	public async Task Overlapping_requests_are_each_authorized_against_their_own_identity()
	{
		await using var pipeline = await BuildAsync(guarded: true);

		var results = await Task.WhenAll(
			Enumerable
				.Range(1, Requests)
				.Select(async id =>
					(Id: id, Status: (await SendRequestAsync(pipeline, id)).StatusCode)
				)
		);

		foreach (var (id, status) in results)
			status.ShouldBe(IsPrivileged(id) ? HttpStatusCode.OK : HttpStatusCode.Forbidden);
	}

	/// <summary>Identifiers in the first half are given the permission and the role, the rest nothing.</summary>
	private static bool IsPrivileged(long identifier) => identifier <= Requests / 2;

	private static async Task<TestPipeline> BuildAsync(
		RequestDelegate? handler = null,
		bool guarded = false
	)
	{
		var permissions = new FakePermissionRepository<long, TestPermission>();
		var roles = new FakeRoleRepository<long, TestRole>();

		for (var id = 1; id <= Requests; id++)
		{
			if (IsPrivileged(id))
			{
				permissions.With(id, TestPermission.Read);
				roles.With(id, TestRole.Manager);
			}
			else
			{
				permissions.With(id, TestPermission.Write);
				roles.With(id, TestRole.Guest);
			}
		}

		object[] metadata = guarded
			?
			[
				AuthEndpointMetadata.Auth(),
				AuthEndpointMetadata.Role(TestRole.Manager),
				AuthEndpointMetadata.Permission(true, TestPermission.Read),
			]
			: [];

		return await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped<LSCoreAuthContextEntity<long>>();
				services.AddSingleton(Configuration());
				services.AddSingleton<
					ILSCoreAuthPermissionIdentityEntityRepository<long, TestPermission>
				>(permissions);
				services.AddSingleton<ILSCoreAuthRoleIdentityEntityRepository<long, TestRole>>(
					roles
				);
				services.AddScoped<
					ILSCoreAuthPermissionManager<long, TestPermission>,
					LSCoreAuthPermissionManager<long, TestPermission>
				>();
				services.AddScoped<
					ILSCoreAuthRoleManager<long, TestRole>,
					LSCoreAuthRoleManager<long, TestRole>
				>();
			})
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			// Stands in for the JwtBearer handler: the userpass middleware only reads the
			// principal, and minting a real token per request would make this a test of BCrypt
			// and JWT signing instead of a test of the context's isolation.
			.Use(
				(context, next) =>
				{
					context.User = Principal(context.Request.Headers["X-Identifier"].ToString());
					return next(context);
				}
			)
			.Use(app => app.UseMiddleware<LSCoreAuthUserPassMiddleware<long>>())
			.Use(app => app.UseMiddleware<LSCoreAuthRoleMiddleware<long, TestRole>>())
			.Use(app => app.UseMiddleware<LSCoreAuthPermissionMiddleware<long, TestPermission>>())
			.MapGet("/test", handler ?? Handler, metadata)
			.UseEndpoints()
			.StartAsync();
	}

	/// <summary>
	/// Holds the scope open for a moment so the requests genuinely overlap rather than queueing
	/// up behind each other on the test server.
	/// </summary>
	private static async Task Handler(HttpContext context)
	{
		await Task.Delay(10);
		await context.Response.WriteAsync("ok");
	}

	private static async Task<string> SendAsync(TestPipeline pipeline, int identifier) =>
		await (await SendRequestAsync(pipeline, identifier)).Content.ReadAsStringAsync();

	private static Task<HttpResponseMessage> SendRequestAsync(TestPipeline pipeline, int identifier)
	{
		var request = new HttpRequestMessage(HttpMethod.Get, "/test");
		request.Headers.Add("X-Identifier", identifier.ToString());
		return pipeline.Client.SendAsync(request);
	}

	private static ClaimsPrincipal Principal(string identifier) =>
		new(
			new ClaimsIdentity(
				[new Claim(LSCoreAuthClaims.Identifier, identifier)],
				// The literal the JwtBearer handler stamps on the identity it builds; the
				// middleware compares against it, so the test has to produce it exactly.
				"AuthenticationTypes.Federation"
			)
		);

	private static LSCoreAuthUserPassConfiguration Configuration() =>
		new()
		{
			SecurityKey = new string('k', LSCoreAuthUserPassConfiguration.MinSecurityKeyBytes),
			Issuer = "issuer",
			Audience = "audience",
		};
}
