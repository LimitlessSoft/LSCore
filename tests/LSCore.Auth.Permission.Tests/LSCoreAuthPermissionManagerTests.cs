using LSCore.Auth.Permission.Domain;
using LSCore.TestKit.Auth;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Permission.Tests;

public class LSCoreAuthPermissionManagerTests
{
	private const long UserId = 7;
	private const long UnknownUserId = 999;

	/// <summary>
	/// The complete decision table for <c>HasPermission</c>. <c>userPermissions</c> is <c>null</c>
	/// when the identifier is unknown to the repository, so the unknown-entity rows sit in the same
	/// table as the rest.
	/// </summary>
	[Theory]
	// Unknown entity: denied before any permission is examined.
	[InlineData("unknown entity, requireAll", null, true, new[] { TestPermission.Read }, false)]
	[InlineData("unknown entity, requireAny", null, false, new[] { TestPermission.Read }, false)]
	// requireAll: every requested permission must be held.
	[InlineData(
		"requireAll, holds all",
		new[] { TestPermission.Read, TestPermission.Write },
		true,
		new[] { TestPermission.Read, TestPermission.Write },
		true
	)]
	[InlineData(
		"requireAll, missing one",
		new[] { TestPermission.Read },
		true,
		new[] { TestPermission.Read, TestPermission.Write },
		false
	)]
	[InlineData(
		"requireAll, missing all",
		new[] { TestPermission.Delete },
		true,
		new[] { TestPermission.Read, TestPermission.Write },
		false
	)]
	[InlineData(
		"requireAll, single held",
		new[] { TestPermission.Read },
		true,
		new[] { TestPermission.Read },
		true
	)]
	[InlineData(
		"requireAll, single missing",
		new[] { TestPermission.Read },
		true,
		new[] { TestPermission.Write },
		false
	)]
	// requireAny: holding one of them is enough.
	[InlineData(
		"requireAny, holds the second",
		new[] { TestPermission.Write },
		false,
		new[] { TestPermission.Read, TestPermission.Write },
		true
	)]
	[InlineData(
		"requireAny, holds none",
		new[] { TestPermission.Delete },
		false,
		new[] { TestPermission.Read, TestPermission.Write },
		false
	)]
	[InlineData(
		"requireAny, holds all",
		new[] { TestPermission.Read, TestPermission.Write },
		false,
		new[] { TestPermission.Read, TestPermission.Write },
		true
	)]
	// Empty and null request arrays fail closed in BOTH modes. `requireAll: true` with an empty
	// array used to fall through to `return requireAll` and grant access to any caller passing one;
	// the guard in front of the loop is what keeps it denied, so these rows are a regression guard.
	[InlineData(
		"requireAll, empty request",
		new[] { TestPermission.Read },
		true,
		new TestPermission[] { },
		false
	)]
	[InlineData(
		"requireAny, empty request",
		new[] { TestPermission.Read },
		false,
		new TestPermission[] { },
		false
	)]
	[InlineData("requireAll, null request", new[] { TestPermission.Read }, true, null, false)]
	[InlineData("requireAny, null request", new[] { TestPermission.Read }, false, null, false)]
	[InlineData("unknown entity, empty request", null, true, new TestPermission[] { }, false)]
	// Duplicates in the request are evaluated like any other entry.
	[InlineData(
		"requireAll, duplicate held",
		new[] { TestPermission.Read },
		true,
		new[] { TestPermission.Read, TestPermission.Read },
		true
	)]
	[InlineData(
		"requireAll, duplicate held plus a missing one",
		new[] { TestPermission.Read },
		true,
		new[] { TestPermission.Read, TestPermission.Read, TestPermission.Write },
		false
	)]
	[InlineData(
		"requireAny, duplicate missing then held",
		new[] { TestPermission.Write },
		false,
		new[] { TestPermission.Read, TestPermission.Read, TestPermission.Write },
		true
	)]
	// The entity holds nothing at all.
	[InlineData(
		"empty entity permissions, requireAll",
		new TestPermission[] { },
		true,
		new[] { TestPermission.Read },
		false
	)]
	[InlineData(
		"empty entity permissions, requireAny",
		new TestPermission[] { },
		false,
		new[] { TestPermission.Read },
		false
	)]
	// Values outside the enum's declared members are compared like any other value.
	[InlineData(
		"undefined value not held",
		new[] { TestPermission.Read },
		true,
		new[] { (TestPermission)999 },
		false
	)]
	[InlineData(
		"undefined value held",
		new[] { (TestPermission)999 },
		true,
		new[] { (TestPermission)999 },
		true
	)]
	public void HasPermission_decides_by_the_requireAll_truth_table(
		string scenario,
		TestPermission[]? userPermissions,
		bool requireAll,
		TestPermission[]? requestedPermissions,
		bool expected
	)
	{
		var repository = new FakePermissionRepository<long, TestPermission>();
		if (userPermissions != null)
			repository.With(UserId, userPermissions);

		var manager = new LSCoreAuthPermissionManager<long, TestPermission>(repository);

		var identifier = userPermissions == null ? UnknownUserId : UserId;

		manager
			.HasPermission(identifier, requireAll, requestedPermissions!)
			.ShouldBe(expected, scenario);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void HasPermission_queries_the_repository_exactly_once_regardless_of_permission_count(
		bool requireAll
	)
	{
		var repository = new FakePermissionRepository<long, TestPermission>().With(
			UserId,
			TestPermission.Read,
			TestPermission.Write,
			TestPermission.Delete,
			TestPermission.Admin
		);
		var manager = new LSCoreAuthPermissionManager<long, TestPermission>(repository);

		manager.HasPermission(
			UserId,
			requireAll,
			TestPermission.Read,
			TestPermission.Write,
			TestPermission.Delete,
			TestPermission.Admin
		);

		repository.Lookups.ShouldBe([UserId]);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void HasPermission_does_not_query_the_repository_for_an_empty_request(bool requireAll)
	{
		var repository = new FakePermissionRepository<long, TestPermission>().With(
			UserId,
			TestPermission.Read
		);
		var manager = new LSCoreAuthPermissionManager<long, TestPermission>(repository);

		manager.HasPermission(UserId, requireAll).ShouldBeFalse();

		repository.Lookups.ShouldBeEmpty();
	}

	[Fact]
	public void HasPermission_stops_at_the_first_held_permission_when_requireAll_is_false()
	{
		var permissions = new RecordingPermissionCollection<TestPermission>(
			TestPermission.Read,
			TestPermission.Write,
			TestPermission.Delete
		);
		var repository = new FakePermissionRepository<long, TestPermission>().With(
			UserId,
			permissions
		);
		var manager = new LSCoreAuthPermissionManager<long, TestPermission>(repository);

		manager
			.HasPermission(
				UserId,
				false,
				TestPermission.Read,
				TestPermission.Write,
				TestPermission.Delete
			)
			.ShouldBeTrue();

		permissions.Probes.ShouldBe([TestPermission.Read]);
	}

	[Fact]
	public void HasPermission_stops_at_the_first_missing_permission_when_requireAll_is_true()
	{
		var permissions = new RecordingPermissionCollection<TestPermission>(TestPermission.Read);
		var repository = new FakePermissionRepository<long, TestPermission>().With(
			UserId,
			permissions
		);
		var manager = new LSCoreAuthPermissionManager<long, TestPermission>(repository);

		manager
			.HasPermission(
				UserId,
				true,
				TestPermission.Write,
				TestPermission.Read,
				TestPermission.Delete
			)
			.ShouldBeFalse();

		permissions.Probes.ShouldBe([TestPermission.Write]);
	}

	/// <summary>
	/// Documents a wart: a permission entity whose collection is null takes the manager down with a
	/// <see cref="NullReferenceException"/> instead of denying. The entity contract does not allow
	/// null, but nothing enforces it, so a repository returning one turns every guarded request into
	/// a 500.
	/// </summary>
	[Fact]
	public void HasPermission_throws_when_the_entity_permission_collection_is_null()
	{
		var repository = new FakePermissionRepository<long, TestPermission>().With(
			UserId,
			(ICollection<TestPermission>)null!
		);
		var manager = new LSCoreAuthPermissionManager<long, TestPermission>(repository);

		Should.Throw<NullReferenceException>(() =>
			manager.HasPermission(UserId, true, TestPermission.Read)
		);
	}

	/// <summary>
	/// Permissions are compared by value equality, so a combined <c>[Flags]</c> value held by the
	/// entity does not satisfy a request for one of its constituents -- the natural reading of a
	/// flags enum, but not what this manager does.
	/// </summary>
	[Fact]
	public void HasPermission_combined_flags_value_does_not_match_its_constituents()
	{
		var repository = new FakePermissionRepository<long, FlagsPermission>().With(
			UserId,
			FlagsPermission.ReadWrite
		);
		var manager = new LSCoreAuthPermissionManager<long, FlagsPermission>(repository);

		manager.HasPermission(UserId, true, FlagsPermission.Read).ShouldBeFalse();
		manager
			.HasPermission(UserId, false, FlagsPermission.Read, FlagsPermission.Write)
			.ShouldBeFalse();
		manager.HasPermission(UserId, true, FlagsPermission.ReadWrite).ShouldBeTrue();
	}

	[Fact]
	public void HasPermission_constituent_flags_do_not_match_a_combined_request()
	{
		var repository = new FakePermissionRepository<long, FlagsPermission>().With(
			UserId,
			FlagsPermission.Read,
			FlagsPermission.Write
		);
		var manager = new LSCoreAuthPermissionManager<long, FlagsPermission>(repository);

		manager.HasPermission(UserId, true, FlagsPermission.ReadWrite).ShouldBeFalse();
	}
}
