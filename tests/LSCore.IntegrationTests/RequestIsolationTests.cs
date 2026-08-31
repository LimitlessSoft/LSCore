using System.Net;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.DependencyInjection;
using LSCore.Exceptions.DependencyInjection;
using LSCore.TestKit.GlobalState;
using LSCore.TestKit.Http;
using LSCore.Validation.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// <c>LSCoreAuthContextEntity</c> is scoped and <c>Container.ServiceProvider</c> is a static, so
/// what a request sees has to come from its own scope no matter how many requests are in flight.
/// The assertions here are all about who saw what, never about timing.
/// </summary>
public class RequestIsolationTests : GlobalStateTestBase
{
	private const int Concurrency = 40;

	[Fact]
	public async Task Concurrent_requests_with_different_identities_never_see_each_other()
	{
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddUserPass()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/whoami", AuthPipeline.WriteAuthContext, AuthEndpointMetadata.Auth())
			.UseEndpoints()
			.StartAsync();

		var identifiers = Enumerable.Range(0, Concurrency).Select(x => $"user-{x:00}").ToList();

		var bodies = await Task.WhenAll(
			identifiers.Select(async identifier =>
			{
				var response = await pipeline.Client.Get(
					"/whoami",
					bearer: AuthPipeline.AccessToken(identifier)
				);
				response.StatusCode.ShouldBe(HttpStatusCode.OK);
				return await response.Body();
			})
		);

		bodies.ShouldBe([.. identifiers.Select(x => $"{x}/User")]);
	}

	[Fact]
	public async Task Sequential_requests_do_not_inherit_the_previous_identity()
	{
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.AddUserPass()
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.MapGet("/whoami", AuthPipeline.WriteAuthContext, AuthEndpointMetadata.Auth())
			.MapGet("/open", AuthPipeline.WriteAuthContext)
			.UseEndpoints()
			.StartAsync();

		var authenticated = await pipeline.Client.Get(
			"/whoami",
			bearer: AuthPipeline.AccessToken()
		);
		var anonymous = await pipeline.Client.Get("/open");

		(await authenticated.Body()).ShouldBe($"{AuthPipeline.Admin}/User");
		(await anonymous.Body()).ShouldBe("-/-");
	}

	[Fact]
	public async Task Concurrent_requests_validate_their_own_payload_through_the_global_container()
	{
		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureBuilder(builder =>
				builder.AddLSCoreDependencyInjection("LSCore.IntegrationTests")
			)
			.Use(app => app.UseLSCoreDependencyInjection())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet(
				"/search",
				context =>
				{
					new SearchRequest
					{
						NameContains = context.Request.Query["nameContains"],
					}.Validate();
					return context.Response.WriteAsync(context.Request.Query["nameContains"]!);
				}
			)
			.StartAsync();

		var requests = Enumerable
			.Range(0, Concurrency)
			.Select(x => x % 2 == 0 ? $"valid-{x:00}" : "")
			.ToList();

		var statuses = await Task.WhenAll(
			requests.Select(async name =>
				(await pipeline.Client.Get($"/search?nameContains={name}")).StatusCode
			)
		);

		statuses.ShouldBe([
			.. requests.Select(x => x.Length == 0 ? HttpStatusCode.BadRequest : HttpStatusCode.OK),
		]);
	}

	[Fact]
	public async Task Hosting_a_second_LSCore_app_takes_the_process_global_container_over()
	{
		// Documents a wart. Container.ServiceProvider is a static settable property assigned by
		// every UseLSCoreDependencyInjection call, so two LSCore applications in one process share
		// one container reference and the last one to start wins it. The assembly scan list behind
		// it accumulates across applications for the same reason.
		await using var validation = new ValidationSampleApp();
		using var validationClient = validation.CreateClient();

		Container.ServiceProvider.ShouldBe(validation.RootProvider());

		await using var mapper = new MapperSampleApp();
		using var mapperClient = mapper.CreateClient();

		Container.ServiceProvider.ShouldBe(mapper.RootProvider());
		Container.ServiceProvider.ShouldNotBe(validation.RootProvider());
		LSCoreGlobalState
			.AssembliesToBeScanned.Select(x => x.GetName().Name)
			.ShouldContain("Sample.Validation.Api");
	}
}
