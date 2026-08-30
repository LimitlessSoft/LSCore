using System.Net;
using Shouldly;
using Xunit;

namespace LSCore.Exceptions.Tests;

public class SubclassingTests
{
	private class UserNotFoundException(string message) : LSCoreNotFoundException(message);

	private sealed class AdminUserNotFoundException(string message)
		: UserNotFoundException(message);

	private sealed class TenantForbiddenException() : LSCoreForbiddenException("wrong tenant");

	private sealed class DomainInternalException() : LSCoreInternalException("internal detail");

	[Fact]
	public async Task Invoke_subclass_of_a_mapped_exception_gets_the_base_status_code()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new UserNotFoundException("no such user"))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
		(await response.Content.ReadAsStringAsync()).ShouldBe("no such user");
	}

	[Fact]
	public async Task Invoke_deep_subclass_still_gets_the_base_status_code()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new AdminUserNotFoundException("no such admin"))
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task Invoke_subclass_of_forbidden_gets_403()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new TenantForbiddenException())
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
		(await response.Content.ReadAsStringAsync()).ShouldBe("wrong tenant");
	}

	[Fact]
	public async Task Invoke_subclass_of_internal_stays_on_the_silent_500_path()
	{
		await using var pipeline = await ExceptionPipeline
			.Handling()
			.Throwing(new DomainInternalException())
			.StartAsync();

		var response = await pipeline.Client.GetAsync("/test");

		response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
		(await response.Content.ReadAsStringAsync()).ShouldBeEmpty();
	}

	[Fact]
	public void The_lscore_exception_types_form_no_hierarchy_among_themselves()
	{
		// The switch arms are checked in source order, so a type deriving from two of these would
		// make the order observable. None does: each derives straight from Exception, which is what
		// keeps the mapping unambiguous no matter how the arms are ordered.
		Type[] types =
		[
			typeof(LSCoreForbiddenException),
			typeof(LSCoreUnauthenticatedException),
			typeof(LSCoreBadRequestException),
			typeof(LSCoreNotFoundException),
			typeof(LSCoreInternalException),
		];

		foreach (var type in types)
			type.BaseType.ShouldBe(typeof(Exception));
	}
}
