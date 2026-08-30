using System.Data.Common;
using LSCore.SortAndPage.Contracts;
using LSCore.SortAndPage.Domain;
using LSCore.TestKit.Data;
using LSCore.TestKit.Logging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace LSCore.SortAndPage.Tests;

/// <summary>
/// What the module actually sends to a relational database. Asserting on the generated SQL is the
/// only way to tell a translated sort from a silent client-side one, or one round trip from two.
/// </summary>
public sealed class GeneratedSqlTests : IDisposable
{
	private readonly SqliteTestDbContextFixture _fixture = new();
	private readonly CapturingLoggerProvider _logs = new();
	private readonly ILoggerFactory _loggerFactory;
	private readonly DbConnection _connection;

	public GeneratedSqlTests()
	{
		var seed = _fixture.CreateContext();
		_connection = seed.Database.GetDbConnection();
		seed.AddRange(SortAndPageTestData.Items(25));
		seed.SaveChanges();
		seed.Dispose();

		_loggerFactory = LoggerFactory.Create(builder =>
			builder.AddProvider(_logs).SetMinimumLevel(LogLevel.Information)
		);
	}

	public void Dispose()
	{
		_loggerFactory.Dispose();
		_fixture.Dispose();
	}

	/// <summary>A context over the same SQLite connection, with every command logged.</summary>
	private TestDbContext CreateContext() =>
		new(
			new DbContextOptionsBuilder<TestDbContext>()
				.UseSqlite(_connection)
				.UseLoggerFactory(_loggerFactory)
				.Options
		);

	private List<string> ExecutedCommands =>
		_logs
			.Entries.Where(x => x.EventId.Id == RelationalEventId.CommandExecuted.Id)
			.Select(x => x.Message)
			.ToList();

	[Fact]
	public void Sorting_by_a_boxed_value_type_property_is_translated_to_order_by()
	{
		// The sort rules are Expression<Func<T, object>>, so an int property arrives as
		// Convert(x.Rank, Object). If that did not translate, EF would throw rather than sort.
		using var context = CreateContext();

		var names = context
			.Set<TestEntity>()
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.Rank),
				SortAndPageTestData.SortRules
			)
			.Select(x => x.Name)
			.ToList();

		names.First().ShouldBe("item-01");
		ExecutedCommands.ShouldHaveSingleItem().ShouldContain("ORDER BY");
	}

	[Fact]
	public void Sorting_by_a_date_time_property_is_translated_to_order_by()
	{
		using var context = CreateContext();

		context
			.Set<TestEntity>()
			.SortQuery(
				SortAndPageTestData.SortBy(TestSortColumn.CreatedAt),
				SortAndPageTestData.SortRules
			)
			.ToList();

		ExecutedCommands.ShouldHaveSingleItem().ShouldContain("ORDER BY");
	}

	[Fact]
	public void Paging_emits_limit_and_offset()
	{
		using var context = CreateContext();

		context
			.Set<TestEntity>()
			.SortAndPageQuery(
				SortAndPageTestData.Page(3, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			)
			.ToList();

		var sql = ExecutedCommands.ShouldHaveSingleItem();
		sql.ShouldContain("LIMIT");
		sql.ShouldContain("OFFSET");
	}

	[Fact]
	public void Paging_without_a_sort_column_emits_no_order_by()
	{
		// Documents a landmine rather than a bug: LIMIT/OFFSET with no ORDER BY leaves the row
		// order up to the engine, so two requests for consecutive pages can legitimately return
		// the same row twice and skip another. Callers must always pass a SortColumn.
		using var context = CreateContext();

		context
			.Set<TestEntity>()
			.SortAndPageQuery(SortAndPageTestData.Page(2, 10), SortAndPageTestData.SortRules)
			.ToList();

		var sql = ExecutedCommands.ShouldHaveSingleItem();
		sql.ShouldNotContain("ORDER BY");
		sql.ShouldContain("LIMIT");
	}

	[Fact]
	public void ToSortedAndPagedResponse_executes_two_separate_queries()
	{
		using var context = CreateContext();

		context
			.Set<TestEntity>()
			.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(1, 10, TestSortColumn.Name),
				SortAndPageTestData.SortRules
			);

		var commands = ExecutedCommands;
		commands.Count.ShouldBe(2);
		commands[0].ShouldContain("COUNT(*)");
		commands[1].ShouldContain("LIMIT");
	}

	[Fact]
	public void Mapped_overload_runs_the_projection_on_the_client()
	{
		// The overload calls AsEnumerable() before Select, so the map never reaches the provider:
		// it can call anything, and the database still returns whole entities.
		using var context = CreateContext();

		var response = context
			.Set<TestEntity>()
			.ToSortedAndPagedResponse(
				SortAndPageTestData.Page(1, 3, TestSortColumn.Name),
				SortAndPageTestData.SortRules,
				x => Untranslatable(x.Name)
			);

		response.Payload.ShouldBe(new[] { "7-item-01", "7-item-02", "7-item-03" });

		var pageQuery = ExecutedCommands.Last();
		pageQuery.ToUpperInvariant().ShouldNotContain("LENGTH");
		pageQuery.ShouldContain("\"Name\"");
	}

	/// <summary>Nothing EF could translate: a plain method call on the client.</summary>
	private static string Untranslatable(string name) => $"{name.Length}-{name}";
}
