using LSCore.Auth.Role.Domain;
using LSCore.TestKit.Auth;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Role.Tests;

public class LSCoreAuthRoleManagerTests
{
	private const long UserId = 7;
	private const long UnknownUserId = 999;

	/// <summary>
	/// The complete decision table for <c>IsInRole</c>. <c>userRole</c> is <c>null</c> when the
	/// identifier is unknown to the repository.
	/// </summary>
	[Theory]
	[InlineData("unknown entity", null, new[] { TestRole.Admin }, false)]
	[InlineData("single requested role, held", TestRole.Admin, new[] { TestRole.Admin }, true)]
	[InlineData("single requested role, not held", TestRole.User, new[] { TestRole.Admin }, false)]
	[InlineData(
		"several requested roles, holds the first",
		TestRole.Manager,
		new[] { TestRole.Manager, TestRole.Admin },
		true
	)]
	[InlineData(
		"several requested roles, holds the last",
		TestRole.Admin,
		new[] { TestRole.Manager, TestRole.Admin },
		true
	)]
	[InlineData(
		"several requested roles, holds none",
		TestRole.Guest,
		new[] { TestRole.Manager, TestRole.Admin },
		false
	)]
	// An empty or null request fails closed: the guard in front of the lookup denies before the
	// entity is ever loaded.
	[InlineData("empty request", TestRole.Admin, new TestRole[] { }, false)]
	[InlineData("null request", TestRole.Admin, null, false)]
	[InlineData("unknown entity, empty request", null, new TestRole[] { }, false)]
	// Duplicates are just repeated entries in the requested set.
	[InlineData(
		"duplicate requested role, held",
		TestRole.Admin,
		new[] { TestRole.Admin, TestRole.Admin },
		true
	)]
	[InlineData(
		"duplicate requested role, not held",
		TestRole.User,
		new[] { TestRole.Admin, TestRole.Admin },
		false
	)]
	// The default enum member is a value like any other, not an "unset" marker.
	[InlineData("default enum member requested", TestRole.Guest, new[] { TestRole.Guest }, true)]
	// Values outside the enum's declared members are compared like any other value.
	[InlineData("undefined value not held", TestRole.Admin, new[] { (TestRole)42 }, false)]
	[InlineData("undefined value held", (TestRole)42, new[] { (TestRole)42 }, true)]
	public void IsInRole_decides_by_the_requested_role_set(
		string scenario,
		TestRole? userRole,
		TestRole[]? requestedRoles,
		bool expected
	)
	{
		var repository = new FakeRoleRepository<long, TestRole>();
		if (userRole != null)
			repository.With(UserId, userRole.Value);

		var manager = new LSCoreAuthRoleManager<long, TestRole>(repository);

		var identifier = userRole == null ? UnknownUserId : UserId;

		manager.IsInRole(identifier, requestedRoles!).ShouldBe(expected, scenario);
	}

	[Fact]
	public void IsInRole_queries_the_repository_exactly_once_regardless_of_role_count()
	{
		var repository = new FakeRoleRepository<long, TestRole>().With(UserId, TestRole.Guest);
		var manager = new LSCoreAuthRoleManager<long, TestRole>(repository);

		manager.IsInRole(UserId, TestRole.Admin, TestRole.Manager, TestRole.User, TestRole.Guest);

		repository.Lookups.ShouldBe([UserId]);
	}

	[Fact]
	public void IsInRole_queries_the_repository_once_for_an_unknown_entity()
	{
		var repository = new FakeRoleRepository<long, TestRole>();
		var manager = new LSCoreAuthRoleManager<long, TestRole>(repository);

		manager.IsInRole(UnknownUserId, TestRole.Admin).ShouldBeFalse();

		repository.Lookups.ShouldBe([UnknownUserId]);
	}

	[Fact]
	public void IsInRole_does_not_query_the_repository_for_an_empty_request()
	{
		var repository = new FakeRoleRepository<long, TestRole>().With(UserId, TestRole.Admin);
		var manager = new LSCoreAuthRoleManager<long, TestRole>(repository);

		manager.IsInRole(UserId).ShouldBeFalse();

		repository.Lookups.ShouldBeEmpty();
	}

	/// <summary>
	/// An entity holds exactly one role and it is compared by value equality, so a combined
	/// <c>[Flags]</c> role neither satisfies a request for one of its constituents nor is satisfied
	/// by them. A flags role enum simply does not work with this manager.
	/// </summary>
	[Fact]
	public void IsInRole_combined_flags_value_does_not_match_its_constituents()
	{
		var combined = new FakeRoleRepository<long, FlagsRole>().With(
			UserId,
			FlagsRole.ReaderWriter
		);
		var combinedManager = new LSCoreAuthRoleManager<long, FlagsRole>(combined);

		combinedManager.IsInRole(UserId, FlagsRole.Reader, FlagsRole.Writer).ShouldBeFalse();
		combinedManager.IsInRole(UserId, FlagsRole.ReaderWriter).ShouldBeTrue();

		var single = new FakeRoleRepository<long, FlagsRole>().With(UserId, FlagsRole.Reader);
		var singleManager = new LSCoreAuthRoleManager<long, FlagsRole>(single);

		singleManager.IsInRole(UserId, FlagsRole.ReaderWriter).ShouldBeFalse();
	}
}
