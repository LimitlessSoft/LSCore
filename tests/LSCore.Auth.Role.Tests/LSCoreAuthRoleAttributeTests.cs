using LSCore.Auth.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Role.Contracts;
using LSCore.Auth.Role.Domain;
using LSCore.TestKit.Auth;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Role.Tests;

public class LSCoreAuthRoleAttributeTests
{
	[Fact]
	public void Roles_preserves_order_and_duplicates()
	{
		var attribute = new LSCoreAuthRoleAttribute<TestRole>(
			TestRole.Manager,
			TestRole.Admin,
			TestRole.Manager
		);

		attribute.Roles.ShouldBe([TestRole.Manager, TestRole.Admin, TestRole.Manager]);
	}

	/// <summary>
	/// Documents an asymmetry with <c>LSCoreAuthPermissionAttribute</c>, which rejects an empty
	/// array in its constructor: the role attribute accepts one, and an endpoint marked that way is
	/// then denied to everyone the manager is asked about. The mistake surfaces as a 403 at runtime
	/// rather than as a startup error.
	/// </summary>
	[Fact]
	public void Constructor_accepts_an_empty_role_array_where_the_permission_attribute_throws()
	{
		var role = new LSCoreAuthRoleAttribute<TestRole>();

		role.Roles.ShouldBeEmpty();

		Should.Throw<ArgumentException>(() => new LSCoreAuthPermissionAttribute<TestRole>());
	}

	[Fact]
	public void An_empty_role_attribute_denies_every_entity()
	{
		var attribute = new LSCoreAuthRoleAttribute<TestRole>();
		var repository = new FakeRoleRepository<long, TestRole>().With(1, TestRole.Admin);
		var manager = new LSCoreAuthRoleManager<long, TestRole>(repository);

		manager.IsInRole(1, attribute.Roles).ShouldBeFalse();
	}

	/// <summary>
	/// A null array is accepted too -- <c>Roles</c> is simply null, and the manager's own null guard
	/// is the only thing that keeps it from throwing.
	/// </summary>
	[Fact]
	public void Constructor_accepts_a_null_role_array()
	{
		var attribute = new LSCoreAuthRoleAttribute<TestRole>(null!);

		attribute.Roles.ShouldBeNull();

		var repository = new FakeRoleRepository<long, TestRole>().With(1, TestRole.Admin);
		var manager = new LSCoreAuthRoleManager<long, TestRole>(repository);

		manager.IsInRole(1, attribute.Roles).ShouldBeFalse();
	}

	[Fact]
	public void Role_attribute_derives_from_LSCoreAuthAttribute()
	{
		new LSCoreAuthRoleAttribute<TestRole>(
			TestRole.Admin
		).ShouldBeAssignableTo<LSCoreAuthAttribute>();
	}

	/// <summary>
	/// The key and user/pass middleware look for a bare <c>LSCoreAuthAttribute</c>, so a role
	/// attribute alone already makes an endpoint require authentication.
	/// </summary>
	[Fact]
	public void Role_attribute_is_matched_as_LSCoreAuthAttribute_metadata()
	{
		new EndpointMetadataCollection(new LSCoreAuthRoleAttribute<TestRole>(TestRole.Admin))
			.GetMetadata<LSCoreAuthAttribute>()
			.ShouldNotBeNull();
	}

	[Fact]
	public void Metadata_lookup_for_one_role_enum_does_not_match_an_attribute_of_another()
	{
		var metadata = new EndpointMetadataCollection(
			new LSCoreAuthRoleAttribute<TestRole>(TestRole.Admin)
		);

		metadata.GetMetadata<LSCoreAuthRoleAttribute<TestRole>>().ShouldNotBeNull();
		metadata.GetMetadata<LSCoreAuthRoleAttribute<AuditRole>>().ShouldBeNull();
	}

	[Fact]
	public void Attribute_can_be_applied_to_a_type_and_read_back_by_its_closed_generic_type()
	{
		var applied = typeof(GuardedTarget).GetCustomAttributes(
			typeof(LSCoreAuthRoleAttribute<TestRole>),
			false
		);

		applied.Length.ShouldBe(1);
		((LSCoreAuthRoleAttribute<TestRole>)applied[0]).Roles.ShouldBe([
			TestRole.Manager,
			TestRole.Admin,
		]);

		typeof(GuardedTarget)
			.GetCustomAttributes(typeof(LSCoreAuthRoleAttribute<AuditRole>), false)
			.ShouldBeEmpty();
	}

	[LSCoreAuthRole<TestRole>(TestRole.Manager, TestRole.Admin)]
	private class GuardedTarget;
}
