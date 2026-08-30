using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using LSCore.Auth.Contracts;
using LSCore.Auth.Contracts.Constants;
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

namespace LSCore.Auth.UserPass.Tests;

public class MiddlewareTests
{
	/// <summary>
	/// The authentication type the JwtBearer handler stamps on the identity it builds. The
	/// middleware compares against this literal, so the tests state it as a literal too.
	/// </summary>
	private const string JwtBearerAuthenticationType = "AuthenticationTypes.Federation";

	[Fact]
	public async Task AuthAll_rejects_an_unauthenticated_request()
	{
		var result = await RunAsync<long>(configure: x => x.AuthAll = true);

		result.Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task An_endpoint_marked_with_the_auth_attribute_rejects_an_unauthenticated_request()
	{
		var result = await RunAsync<long>(metadata: [AuthEndpointMetadata.Auth()]);

		result.Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Fact]
	public async Task An_unmarked_endpoint_is_reachable_unauthenticated()
	{
		var result = await RunAsync<long>();

		result.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
		result.Context.ShouldNotBeNull().NotAuthenticated.ShouldBeTrue();
	}

	/// <summary>
	/// With <c>BreakOnFailedAuth</c> off the request is expected to continue as an anonymous one;
	/// the guarded endpoint is then responsible for its own checks.
	/// </summary>
	[Fact]
	public async Task BreakOnFailedAuth_disabled_lets_an_unauthenticated_request_continue()
	{
		var result = await RunAsync<long>(
			configure: x =>
			{
				x.AuthAll = true;
				x.BreakOnFailedAuth = false;
			},
			metadata: [AuthEndpointMetadata.Auth()]
		);

		result.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
		result.Context.ShouldNotBeNull().NotAuthenticated.ShouldBeTrue();
	}

	[Fact]
	public async Task An_authenticated_request_populates_the_auth_context()
	{
		var result = await RunAsync<long>(Principal("42"), metadata: [AuthEndpointMetadata.Auth()]);

		result.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
		var context = result.Context.ShouldNotBeNull();
		context.Identifier.ShouldBe(42);
		context.Type.ShouldBe(LSCoreAuthEntityType.User);
		context.IsAuthenticated.ShouldBeTrue();
	}

	/// <summary>
	/// The identity is only parsed when its authentication type is the JwtBearer default literal.
	/// If that default ever changed, authentication would keep succeeding while the auth context
	/// silently stopped being populated -- a fail-open into "authenticated but no identifier". This
	/// test is the tripwire for that.
	/// </summary>
	[Fact]
	public async Task The_auth_context_is_only_populated_for_the_jwt_bearer_authentication_type()
	{
		var result = await RunAsync<long>(
			Principal("42", authenticationType: "SomeOtherScheme"),
			metadata: [AuthEndpointMetadata.Auth()]
		);

		result.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
		result.Context.ShouldNotBeNull().NotAuthenticated.ShouldBeTrue();
	}

	/// <summary>
	/// A token that authenticates but carries no identifier leaves the context empty. The request
	/// itself is let through, so it is only the role and permission middleware further down that
	/// turn it into a 401.
	/// </summary>
	[Fact]
	public async Task An_authenticated_request_without_an_identifier_claim_leaves_the_context_empty()
	{
		var result = await RunAsync<long>(
			PrincipalWithoutIdentifier(),
			metadata: [AuthEndpointMetadata.Auth()]
		);

		result.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
		result.Context.ShouldNotBeNull().NotAuthenticated.ShouldBeTrue();
	}

	[Fact]
	public async Task An_authenticated_request_without_an_identifier_claim_fails_role_authorization()
	{
		var result = await RunAsync<long>(
			PrincipalWithoutIdentifier(),
			metadata: [AuthEndpointMetadata.Auth(), AuthEndpointMetadata.Role(TestRole.Admin)],
			services: services =>
			{
				services.AddScoped<
					ILSCoreAuthRoleIdentityEntityRepository<long, TestRole>,
					FakeRoleRepository<long, TestRole>
				>();
				services.AddScoped<
					ILSCoreAuthRoleManager<long, TestRole>,
					LSCoreAuthRoleManager<long, TestRole>
				>();
			},
			downstream: app => app.UseLSCoreAuthRole<long, TestRole>()
		);

		result.Response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
	}

	[Theory]
	[InlineData("42")]
	[InlineData("0")]
	[InlineData("-1")]
	public async Task A_long_identifier_claim_is_converted(string claimValue)
	{
		var result = await RunAsync<long>(Principal(claimValue));

		result.Context.ShouldNotBeNull().Identifier.ShouldBe(long.Parse(claimValue));
	}

	[Fact]
	public async Task An_int_identifier_claim_is_converted()
	{
		var result = await RunAsync<int>(Principal("7"));

		result.Context.ShouldNotBeNull().Identifier.ShouldBe(7);
	}

	[Fact]
	public async Task A_guid_identifier_claim_is_converted()
	{
		var identifier = Guid.NewGuid();

		var result = await RunAsync<Guid>(Principal(identifier.ToString()));

		result.Context.ShouldNotBeNull().Identifier.ShouldBe(identifier);
	}

	[Fact]
	public async Task A_string_identifier_claim_is_converted()
	{
		var result = await RunAsync<string>(Principal("user@example.com"));

		result.Context.ShouldNotBeNull().Identifier.ShouldBe("user@example.com");
	}

	/// <summary>
	/// Documents a wart. The claim is signed, so its value is not attacker-controlled, but a token
	/// minted for a differently-typed identifier makes <c>TypeConverter.ConvertFrom</c> throw out
	/// of the middleware unhandled: the caller gets a 500 where a 401 would say what is wrong.
	/// </summary>
	[Fact]
	public async Task A_claim_that_does_not_convert_to_the_identifier_type_yields_a_500()
	{
		var result = await RunAsync<long>(Principal("abc"));

		result.Response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}

	/// <summary>
	/// Documents a wart: an identifier type without a <c>TypeConverter</c> is a compile-time-legal
	/// configuration that only fails on the first authenticated request, as a 500.
	/// </summary>
	[Fact]
	public async Task An_identifier_type_without_a_converter_yields_a_500()
	{
		var result = await RunAsync<UnconvertibleIdentifier>(Principal("42"));

		result.Response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
	}

	/// <summary>
	/// Documents a wart: a converter that returns null assigns null and then marks the context as
	/// a user, so the request ends up authenticated to the bearer handler but unauthenticated to
	/// LSCore, with nothing logged either way.
	/// </summary>
	[Fact]
	public async Task A_converter_that_returns_null_leaves_the_context_unauthenticated()
	{
		var result = await RunAsync<NullConvertingIdentifier>(Principal("42"));

		result.Response.StatusCode.ShouldBe(HttpStatusCode.OK);
		var context = result.Context.ShouldNotBeNull();
		context.Identifier.ShouldBeNull();
		context.NotAuthenticated.ShouldBeTrue();
	}

	/// <summary>
	/// A key-authenticated request never carries a bearer identity, so the userpass middleware
	/// must leave the context the key middleware populated exactly as it found it.
	/// </summary>
	[Fact]
	public async Task A_key_authenticated_context_is_left_alone()
	{
		var result = await RunAsync<long>(
			configure: x => x.BreakOnFailedAuth = false,
			beforeMiddleware: (context, next) =>
			{
				var entity = context.RequestServices.GetRequiredService<
					LSCoreAuthContextEntity<long>
				>();
				entity.Type = LSCoreAuthEntityType.Key;
				entity.Identifier = 1;
				return next(context);
			}
		);

		var context = result.Context.ShouldNotBeNull();
		context.Type.ShouldBe(LSCoreAuthEntityType.Key);
		context.Identifier.ShouldBe(1);
	}

	/// <summary>
	/// The auth context is registered scoped, so two requests in flight at the same time must
	/// never see each other's identifier. A singleton registration here would cross-authenticate
	/// users under load.
	/// </summary>
	[Fact]
	public async Task The_auth_context_is_scoped_per_request()
	{
		var instances = new ConcurrentBag<LSCoreAuthContextEntity<long>>();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
			{
				services.AddScoped<LSCoreAuthContextEntity<long>>();
				services.AddSingleton(Fixtures.Configuration(x => x.BreakOnFailedAuth = false));
			})
			.UseRouting()
			.Use(
				(context, next) =>
				{
					context.User = Principal(context.Request.Headers["X-Identifier"].ToString());
					return next(context);
				}
			)
			.Use(app => app.UseMiddleware<LSCoreAuthUserPassMiddleware<long>>())
			.MapGet(
				"/test",
				async context =>
				{
					var entity = context.RequestServices.GetRequiredService<
						LSCoreAuthContextEntity<long>
					>();
					instances.Add(entity);
					// Hold the scope open long enough for the two requests to genuinely overlap.
					await Task.Delay(50);
					await context.Response.WriteAsync(entity.Identifier.ToString());
				}
			)
			.UseEndpoints()
			.StartAsync();

		var first = SendAsync(pipeline, "1");
		var second = SendAsync(pipeline, "2");
		var bodies = await Task.WhenAll(first, second);

		bodies.ShouldBe(["1", "2"]);
		instances.Count.ShouldBe(2);
		instances.Cast<object>().Distinct(ReferenceEqualityComparer.Instance).Count().ShouldBe(2);
	}

	private static async Task<string> SendAsync(TestPipeline pipeline, string identifier)
	{
		var request = new HttpRequestMessage(HttpMethod.Get, "/test");
		request.Headers.Add("X-Identifier", identifier);
		var response = await pipeline.Client.SendAsync(request);
		return await response.Content.ReadAsStringAsync();
	}

	private static ClaimsPrincipal Principal(
		string identifier,
		string authenticationType = JwtBearerAuthenticationType
	) =>
		new(
			new ClaimsIdentity(
				[new Claim(LSCoreAuthClaims.Identifier, identifier)],
				authenticationType
			)
		);

	private static ClaimsPrincipal PrincipalWithoutIdentifier() =>
		new(new ClaimsIdentity([new Claim("some", "claim")], JwtBearerAuthenticationType));

	private static async Task<PipelineResult<TIdentifier>> RunAsync<TIdentifier>(
		ClaimsPrincipal? user = null,
		Action<LSCoreAuthUserPassConfiguration>? configure = null,
		object[]? metadata = null,
		Action<IServiceCollection>? services = null,
		Action<WebApplication>? downstream = null,
		Func<HttpContext, RequestDelegate, Task>? beforeMiddleware = null
	)
	{
		LSCoreAuthContextEntity<TIdentifier>? captured = null;

		var builder = new MiddlewarePipelineBuilder()
			.ConfigureServices(collection =>
			{
				collection.AddScoped<LSCoreAuthContextEntity<TIdentifier>>();
				collection.AddSingleton(Fixtures.Configuration(configure));
				services?.Invoke(collection);
			})
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting();

		if (user != null)
			builder.Use(
				(context, next) =>
				{
					context.User = user;
					return next(context);
				}
			);

		if (beforeMiddleware != null)
			builder.Use(beforeMiddleware);

		builder.Use(app => app.UseMiddleware<LSCoreAuthUserPassMiddleware<TIdentifier>>());

		if (downstream != null)
			builder.Use(downstream);

		await using var pipeline = await builder
			.MapGet(
				"/test",
				context =>
				{
					captured = context.RequestServices.GetRequiredService<
						LSCoreAuthContextEntity<TIdentifier>
					>();
					return context.Response.WriteAsync("ok");
				},
				metadata ?? []
			)
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");
		return new PipelineResult<TIdentifier>(response, captured);
	}

	private sealed record PipelineResult<TIdentifier>(
		HttpResponseMessage Response,
		LSCoreAuthContextEntity<TIdentifier>? Context
	);
}

/// <summary>An identifier type <c>TypeDescriptor</c> has no string converter for.</summary>
public sealed class UnconvertibleIdentifier
{
	public long Value { get; set; }
}

/// <summary>A <c>TypeConverter</c> that accepts strings and hands back null.</summary>
public sealed class NullReturningConverter : TypeConverter
{
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
		sourceType == typeof(string);

	public override object? ConvertFrom(
		ITypeDescriptorContext? context,
		CultureInfo? culture,
		object value
	) => null;
}

/// <summary>An identifier type whose converter accepts strings and hands back null.</summary>
[TypeConverter(typeof(NullReturningConverter))]
public sealed class NullConvertingIdentifier;
