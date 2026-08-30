using LSCore.Auth.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Role.Contracts;
using LSCore.TestKit.Auth;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace LSCore.Auth.Permission.Tests;

public class LSCoreAuthPermissionAttributeTests
{
	[Fact]
	public void Constructor_with_no_permissions_throws_naming_the_parameter()
	{
		var exception = Should.Throw<ArgumentException>(() =>
			new LSCoreAuthPermissionAttribute<TestPermission>()
		);

		exception.ParamName.ShouldBe("permissions");
	}

	[Fact]
	public void Constructor_with_a_null_permission_array_throws_naming_the_parameter()
	{
		var exception = Should.Throw<ArgumentException>(() =>
			new LSCoreAuthPermissionAttribute<TestPermission>(null!)
		);

		exception.ParamName.ShouldBe("permissions");
	}

	[Fact]
	public void Constructor_with_requireAll_and_no_permissions_still_throws_from_the_chained_constructor()
	{
		var exception = Should.Throw<ArgumentException>(() =>
			new LSCoreAuthPermissionAttribute<TestPermission>(false)
		);

		exception.ParamName.ShouldBe("permissions");
	}

	[Fact]
	public void Constructor_without_requireAll_defaults_to_requiring_all()
	{
		var attribute = new LSCoreAuthPermissionAttribute<TestPermission>(
			TestPermission.Read,
			TestPermission.Write
		);

		attribute.RequireAll.ShouldBeTrue();
		attribute.Permissions.ShouldBe([TestPermission.Read, TestPermission.Write]);
	}

	/// <summary>
	/// <c>RequireAll</c> carries an <c>= true</c> initializer and the two-argument constructor
	/// chains to the one-argument one before assigning it, so <c>requireAll: false</c> only
	/// survives because the assignment runs last.
	/// </summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Constructor_with_requireAll_keeps_the_value_it_was_given(bool requireAll)
	{
		var attribute = new LSCoreAuthPermissionAttribute<TestPermission>(
			requireAll,
			TestPermission.Read
		);

		attribute.RequireAll.ShouldBe(requireAll);
	}

	[Fact]
	public void Permissions_preserves_order_and_duplicates()
	{
		var attribute = new LSCoreAuthPermissionAttribute<TestPermission>(
			TestPermission.Write,
			TestPermission.Read,
			TestPermission.Write
		);

		attribute.Permissions.ShouldBe([
			TestPermission.Write,
			TestPermission.Read,
			TestPermission.Write,
		]);
	}

	[Fact]
	public void Permission_and_role_attributes_both_derive_from_LSCoreAuthAttribute()
	{
		var permission = new LSCoreAuthPermissionAttribute<TestPermission>(TestPermission.Read);
		var role = new LSCoreAuthRoleAttribute<TestRole>(TestRole.Admin);

		permission.ShouldBeAssignableTo<LSCoreAuthAttribute>();
		role.ShouldBeAssignableTo<LSCoreAuthAttribute>();
	}

	/// <summary>
	/// The key and user/pass middleware look for a bare <c>LSCoreAuthAttribute</c>, so marking an
	/// endpoint with a permission or role attribute alone is enough to make it require
	/// authentication.
	/// </summary>
	[Fact]
	public void Permission_and_role_attributes_are_matched_as_LSCoreAuthAttribute_metadata()
	{
		new EndpointMetadataCollection(
			new LSCoreAuthPermissionAttribute<TestPermission>(TestPermission.Read)
		)
			.GetMetadata<LSCoreAuthAttribute>()
			.ShouldNotBeNull();

		new EndpointMetadataCollection(new LSCoreAuthRoleAttribute<TestRole>(TestRole.Admin))
			.GetMetadata<LSCoreAuthAttribute>()
			.ShouldNotBeNull();
	}

	/// <summary>
	/// Generic attributes are closed per enum, and metadata is matched by exact type. A consumer
	/// with two permission enums who registers the middleware for only one of them gets no
	/// enforcement at all for the other -- silently, since the attribute is still applied.
	/// </summary>
	[Fact]
	public void Metadata_lookup_for_one_permission_enum_does_not_match_an_attribute_of_another()
	{
		var metadata = new EndpointMetadataCollection(
			new LSCoreAuthPermissionAttribute<TestPermission>(TestPermission.Read)
		);

		metadata.GetMetadata<LSCoreAuthPermissionAttribute<TestPermission>>().ShouldNotBeNull();
		metadata.GetMetadata<LSCoreAuthPermissionAttribute<BillingPermission>>().ShouldBeNull();
	}

	[Fact]
	public void Metadata_lookup_finds_each_enum_when_both_attributes_are_applied()
	{
		var metadata = new EndpointMetadataCollection(
			new LSCoreAuthPermissionAttribute<TestPermission>(TestPermission.Read),
			new LSCoreAuthPermissionAttribute<BillingPermission>(BillingPermission.IssueRefund)
		);

		metadata
			.GetMetadata<LSCoreAuthPermissionAttribute<TestPermission>>()!
			.Permissions.ShouldBe([TestPermission.Read]);
		metadata
			.GetMetadata<LSCoreAuthPermissionAttribute<BillingPermission>>()!
			.Permissions.ShouldBe([BillingPermission.IssueRefund]);
	}

	[Fact]
	public void Attribute_can_be_applied_to_a_type_and_read_back_by_its_closed_generic_type()
	{
		var applied = typeof(GuardedTarget).GetCustomAttributes(
			typeof(LSCoreAuthPermissionAttribute<TestPermission>),
			false
		);

		applied.Length.ShouldBe(1);
		((LSCoreAuthPermissionAttribute<TestPermission>)applied[0]).RequireAll.ShouldBeFalse();

		typeof(GuardedTarget)
			.GetCustomAttributes(typeof(LSCoreAuthPermissionAttribute<BillingPermission>), false)
			.ShouldBeEmpty();
	}

	[LSCoreAuthPermission<TestPermission>(false, TestPermission.Read, TestPermission.Write)]
	private class GuardedTarget;
}
