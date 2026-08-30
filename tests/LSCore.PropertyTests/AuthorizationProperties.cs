using CsCheck;
using LSCore.Auth.Permission.Domain;
using LSCore.Auth.Role.Domain;
using LSCore.TestKit.Auth;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// The permission and role truth tables, checked against a set-theoretic model over every
/// combination of held and requested values rather than the hand-written rows in
/// <c>LSCore.Auth.Permission.Tests</c> and <c>LSCore.Auth.Role.Tests</c>.
/// </summary>
public class AuthorizationProperties
{
	private const long Identifier = 7;
	private const long UnknownIdentifier = 99;

	private static readonly Gen<TestPermission[]> Permissions = Gen.Enum<TestPermission>().Array[
		0,
		6
	];
	private static readonly Gen<TestPermission[]> RequestedPermissions =
		Gen.Enum<TestPermission>().Array[1, 6];
	private static readonly Gen<TestRole[]> Roles = Gen.Enum<TestRole>().Array[0, 6];
	private static readonly Gen<TestRole[]> RequestedRoles = Gen.Enum<TestRole>().Array[1, 6];

	/// <summary>
	/// For a non-empty request, <c>requireAll</c> is set intersection and <c>requireAny</c> is set
	/// overlap -- nothing more. Duplicates in either array are irrelevant, and so is order, which
	/// matters because the implementation short-circuits and could otherwise depend on both.
	/// </summary>
	[Fact]
	public void HasPermission_is_All_and_Any_over_the_held_permissions()
	{
		Gen.Select(Permissions, RequestedPermissions)
			.Sample(
				(held, requested) =>
				{
					var manager = PermissionManager(held);

					manager
						.HasPermission(Identifier, true, requested)
						.ShouldBe(requested.All(held.Contains));
					manager
						.HasPermission(Identifier, false, requested)
						.ShouldBe(requested.Any(held.Contains));
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// An empty request is denied in both modes.
	///
	/// <para>
	/// This is where the truth table stops being <c>All</c>/<c>Any</c>: <c>All</c> over an empty
	/// set is vacuously true, and an earlier version of the manager did exactly that -- it fell
	/// through the loop to <c>return requireAll</c> and granted access to an endpoint whose
	/// attribute listed no permissions. It now fails closed before the repository is even
	/// consulted, and this property is what keeps it that way.
	/// </para>
	/// </summary>
	[Fact]
	public void HasPermission_denies_an_empty_request_in_both_modes()
	{
		Gen.Select(Permissions, Gen.Bool)
			.Sample(
				(held, requireAll) =>
					PermissionManager(held)
						.HasPermission(Identifier, requireAll, [])
						.ShouldBeFalse(),
				iter: Iterations.Pure
			);
	}

	[Fact]
	public void HasPermission_denies_an_unknown_identifier_whatever_is_requested()
	{
		Gen.Select(Permissions, Permissions, Gen.Bool)
			.Sample(
				(held, requested, requireAll) =>
					PermissionManager(held)
						.HasPermission(UnknownIdentifier, requireAll, requested)
						.ShouldBeFalse(),
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// The repository is consulted at most once per call, however many permissions are requested.
	/// A manager that looked the user up per permission would still satisfy the truth table above
	/// while turning one authorization check into N database round trips.
	/// </summary>
	[Fact]
	public void HasPermission_never_looks_the_entity_up_more_than_once()
	{
		Gen.Select(Permissions, Permissions, Gen.Bool)
			.Sample(
				(held, requested, requireAll) =>
				{
					var repository = Repository(held);

					new LSCoreAuthPermissionManager<long, TestPermission>(repository).HasPermission(
						Identifier,
						requireAll,
						requested
					);

					repository.Lookups.Count.ShouldBeLessThanOrEqualTo(1);
				},
				iter: Iterations.Pure
			);
	}

	/// <summary>
	/// An entity holds exactly one role, so membership is plain containment of that role in the
	/// requested set -- there is no <c>requireAll</c> counterpart to get wrong.
	/// </summary>
	[Fact]
	public void IsInRole_is_containment_of_the_held_role_in_the_requested_roles()
	{
		Gen.Select(Gen.Enum<TestRole>(), RequestedRoles)
			.Sample(
				(held, requested) =>
					RoleManager(held)
						.IsInRole(Identifier, requested)
						.ShouldBe(requested.Contains(held)),
				iter: Iterations.Pure
			);
	}

	/// <summary>An empty request fails closed, the same way the permission manager does.</summary>
	[Fact]
	public void IsInRole_denies_an_empty_request_and_an_unknown_identifier()
	{
		Gen.Select(Gen.Enum<TestRole>(), Roles)
			.Sample(
				(held, requested) =>
				{
					RoleManager(held).IsInRole(Identifier, []).ShouldBeFalse();
					RoleManager(held).IsInRole(UnknownIdentifier, requested).ShouldBeFalse();
				},
				iter: Iterations.Pure
			);
	}

	private static FakePermissionRepository<long, TestPermission> Repository(
		TestPermission[] held
	) => new FakePermissionRepository<long, TestPermission>().With(Identifier, held);

	private static LSCoreAuthPermissionManager<long, TestPermission> PermissionManager(
		TestPermission[] held
	) => new(Repository(held));

	private static LSCoreAuthRoleManager<long, TestRole> RoleManager(TestRole held) =>
		new(new FakeRoleRepository<long, TestRole>().With(Identifier, held));
}
