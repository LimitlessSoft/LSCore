using System.Net;
using System.Text.Json;
using LSCore.Auth.Permission.DependencyInjection;
using LSCore.Auth.UserPass.DependencyInjection;
using LSCore.DependencyInjection;
using LSCore.Exceptions;
using LSCore.Exceptions.DependencyInjection;
using LSCore.Mapper.Domain;
using LSCore.Repository;
using LSCore.Repository.Contracts;
using LSCore.SortAndPage.Domain;
using LSCore.TestKit.Auth;
using LSCore.TestKit.Data;
using LSCore.TestKit.GlobalState;
using LSCore.TestKit.Http;
using LSCore.TestKit.Logging;
using LSCore.Validation.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace LSCore.IntegrationTests;

/// <summary>
/// Where the modules meet: validation, mapping, the repository and paging all surface their
/// failures as exceptions, and only the exceptions middleware turns those into status codes.
/// Everything here resolves through the process-global container, hence the global-state base.
/// </summary>
public class CrossModuleTests : GlobalStateTestBase
{
	private static MiddlewarePipelineBuilder WithDependencyInjection(
		MiddlewarePipelineBuilder pipeline
	) =>
		pipeline
			.ConfigureBuilder(builder =>
				builder.AddLSCoreDependencyInjection("LSCore.IntegrationTests")
			)
			.Use(app => app.UseLSCoreDependencyInjection());

	private static Task Search(HttpContext context)
	{
		new SearchRequest { NameContains = context.Request.Query["nameContains"] }.Validate();
		return context.Response.WriteAsync("searched");
	}

	[Fact]
	public async Task Validate_failure_becomes_a_400_carrying_the_failures_as_json()
	{
		await using var pipeline = await WithDependencyInjection(new MiddlewarePipelineBuilder())
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet("/search", Search)
			.StartAsync();

		var response = await pipeline.Client.Get("/search?nameContains=");

		response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
		response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
		(await response.Json()).ValueKind.ShouldBe(JsonValueKind.Array);
	}

	[Fact]
	public async Task Validate_failure_escapes_unmapped_without_the_exceptions_middleware()
	{
		// Validation only ever throws; the 400 is entirely the middleware's doing. Leave the
		// middleware out and a rejected request is an unhandled 500 instead.
		await using var pipeline = await WithDependencyInjection(new MiddlewarePipelineBuilder())
			.MapGet("/search", Search)
			.StartAsync();

		await Should.ThrowAsync<LSCoreBadRequestException>(() =>
			pipeline.Client.Get("/search?nameContains=")
		);
	}

	[Fact]
	public async Task Validate_without_UseLSCoreDependencyInjection_asks_for_it_by_name()
	{
		// UseLSCoreDependencyInjection only assigns a static property, so where it sits in the
		// pipeline makes no difference -- what matters is that it is called at all. Skip it and
		// every Validate() in the application throws with the call to make.
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureBuilder(builder => builder.Logging.AddProvider(logs))
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet("/search", Search)
			.StartAsync();

		var response = await pipeline.Client.Get("/search?nameContains=alpha");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		logs.For<LSCoreExceptionsHandleMiddleware>()
			.Last()
			.Exception.ShouldBeOfType<InvalidOperationException>()
			.Message.ShouldContain("UseLSCoreDependencyInjection");
	}

	[Fact]
	public async Task Validate_without_a_registered_validator_names_the_type_it_wanted_one_for()
	{
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await WithDependencyInjection(new MiddlewarePipelineBuilder())
			.ConfigureBuilder(builder => builder.Logging.AddProvider(logs))
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet(
				"/unvalidated",
				_ =>
				{
					new TestEntityDto().Validate();
					return Task.CompletedTask;
				}
			)
			.StartAsync();

		var response = await pipeline.Client.Get("/unvalidated");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		logs.For<LSCoreExceptionsHandleMiddleware>()
			.Last()
			.Exception.ShouldBeOfType<InvalidOperationException>()
			.Message.ShouldContain("No validator registered for");
	}

	[Fact]
	public async Task ToMapped_without_a_registered_mapper_names_both_types()
	{
		// Regression guard: an unregistered mapper used to be reported as an ArgumentNullException
		// about a "source" argument the caller never passed.
		var logs = new CapturingLoggerProvider();

		await using var pipeline = await WithDependencyInjection(new MiddlewarePipelineBuilder())
			.ConfigureBuilder(builder => builder.Logging.AddProvider(logs))
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet(
				"/unmapped",
				_ =>
				{
					new TestEntity().ToMapped<TestEntity, UnmappedDto>();
					return Task.CompletedTask;
				}
			)
			.StartAsync();

		var response = await pipeline.Client.Get("/unmapped");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		logs.For<LSCoreExceptionsHandleMiddleware>()
			.Last()
			.Exception.ShouldBeOfType<InvalidOperationException>()
			.Message.ShouldContain(nameof(UnmappedDto));
	}

	[Fact]
	public async Task Repository_miss_becomes_a_404_through_the_exceptions_middleware()
	{
		using var database = new SqliteTestDbContextFixture();

		await using var pipeline = await new MiddlewarePipelineBuilder()
			.ConfigureServices(services =>
				services.AddScoped<ILSCoreDbContext>(_ => database.CreateContext())
			)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.MapGet(
				"/entities/404",
				context =>
				{
					Repository(context).Get(4_04);
					return Task.CompletedTask;
				}
			)
			.StartAsync();

		var response = await pipeline.Client.Get("/entities/404");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task One_request_walks_auth_validation_repository_paging_and_mapping()
	{
		using var database = new SqliteTestDbContextFixture();
		Seed(database);

		await using var pipeline = await WithDependencyInjection(new MiddlewarePipelineBuilder())
			.AddUserPass()
			.AddPermission()
			.ConfigureServices(services =>
				services.AddScoped<ILSCoreDbContext>(_ => database.CreateContext())
			)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.MapGet(
				"/entities",
				SearchEntities,
				AuthEndpointMetadata.Permission(true, TestPermission.Read, TestPermission.Write)
			)
			.UseEndpoints()
			.StartAsync();

		var response = await pipeline.Client.Get(
			"/entities?nameContains=alpha&pageSize=5&currentPage=2",
			bearer: AuthPipeline.AccessToken()
		);

		response.StatusCode.ShouldBe(HttpStatusCode.OK);

		var body = await response.Json();
		var payload = body.GetProperty("payload");
		var pagination = body.GetProperty("pagination");

		pagination.GetProperty("totalCount").GetInt32().ShouldBe(12);
		pagination.GetProperty("totalPages").GetInt32().ShouldBe(3);
		pagination.GetProperty("page").GetInt32().ShouldBe(2);
		payload
			.EnumerateArray()
			.Select(x => x.GetProperty("name").GetString())
			.ShouldBe(["alpha-06", "alpha-07", "alpha-08", "alpha-09", "alpha-10"]);
		payload
			.EnumerateArray()
			.First()
			.EnumerateObject()
			.Select(x => x.Name)
			.ShouldBe(["id", "name"], ignoreOrder: true);
	}

	[Fact]
	public async Task Insufficient_permission_stops_the_request_before_it_reaches_validation()
	{
		using var database = new SqliteTestDbContextFixture();

		await using var pipeline = await WithDependencyInjection(new MiddlewarePipelineBuilder())
			.AddUserPass()
			.AddPermission()
			.ConfigureServices(services =>
				services.AddScoped<ILSCoreDbContext>(_ => database.CreateContext())
			)
			.Use(app => app.UseLSCoreExceptionsHandler())
			.UseRouting()
			.Use(app => app.UseLSCoreAuthUserPass<string>())
			.Use(app => app.UseLSCoreAuthPermission<string, TestPermission>())
			.MapGet(
				"/entities",
				SearchEntities,
				AuthEndpointMetadata.Permission(true, TestPermission.Write)
			)
			.UseEndpoints()
			.StartAsync();

		// An invalid query as well, to prove the 403 is decided before the endpoint runs.
		var response = await pipeline.Client.Get(
			"/entities?nameContains=&pageSize=0",
			bearer: AuthPipeline.AccessToken(AuthPipeline.Reader)
		);

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
	}

	private static LSCoreRepositoryBase<TestEntity> Repository(HttpContext context) =>
		new(context.RequestServices.GetRequiredService<ILSCoreDbContext>());

	private static void Seed(SqliteTestDbContextFixture database)
	{
		var repository = new LSCoreRepositoryBase<TestEntity>(database.CreateContext());
		repository.Insert([
			.. Enumerable
				.Range(1, 12)
				.Select(x => new TestEntity { Name = $"alpha-{x:00}", Rank = x }),
			.. Enumerable.Range(1, 3).Select(x => new TestEntity { Name = $"beta-{x:00}" }),
		]);
	}

	private static Task SearchEntities(HttpContext context)
	{
		var request = new SearchRequest { NameContains = context.Request.Query["nameContains"] };
		request.Validate();

		var query = new TestEntityQuery
		{
			SortColumn = TestEntitySortColumn.Name,
			PageSize = int.Parse(context.Request.Query["pageSize"]!),
			CurrentPage = int.Parse(context.Request.Query["currentPage"]!),
		};

		var response = Repository(context)
			.GetMultiple()
			.Where(x => x.Name.Contains(request.NameContains!))
			.ToSortedAndPagedResponse<TestEntity, TestEntitySortColumn, TestEntityDto>(
				query,
				TestEntitySortRules.Rules,
				x => x.ToMapped<TestEntity, TestEntityDto>()
			);

		return context.Response.WriteAsJsonAsync(response);
	}
}
