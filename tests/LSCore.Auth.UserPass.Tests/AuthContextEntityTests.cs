using LSCore.Auth.Contracts;
using Shouldly;
using Xunit;

namespace LSCore.Auth.UserPass.Tests;

/// <summary>
/// <see cref="LSCoreAuthContextEntity{T}"/> is what the role and permission middleware read to
/// decide whether a request is authenticated, so every one of these is a security boundary.
/// </summary>
public class AuthContextEntityTests
{
	[Fact]
	public void A_fresh_context_is_not_authenticated()
	{
		var context = new LSCoreAuthContextEntity<long>();

		context.IsAuthenticated.ShouldBeFalse();
		context.NotAuthenticated.ShouldBeTrue();
	}

	[Fact]
	public void A_context_with_both_a_type_and_an_identifier_is_authenticated()
	{
		var context = new LSCoreAuthContextEntity<long>
		{
			Type = LSCoreAuthEntityType.User,
			Identifier = 42,
		};

		context.IsAuthenticated.ShouldBeTrue();
		context.NotAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public void An_identifier_without_a_type_is_not_authenticated()
	{
		var context = new LSCoreAuthContextEntity<long> { Identifier = 42 };

		context.IsAuthenticated.ShouldBeFalse();
	}

	/// <summary>
	/// The regression guard for the value-type hole. <c>Identifier != null</c> is always true once
	/// <c>T</c> is a struct, so a plain null check would collapse to <c>Type != null</c> and every
	/// request that set only the type -- the exact shape of a token with no identifier claim --
	/// would be treated as authenticated user 0. Assignment is tracked explicitly instead, and
	/// these four cases are the ones that would diverge if it stopped being.
	/// </summary>
	[Fact]
	public void A_type_without_an_identifier_is_not_authenticated_for_a_long()
	{
		new LSCoreAuthContextEntity<long>
		{
			Type = LSCoreAuthEntityType.User,
		}.IsAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public void A_type_without_an_identifier_is_not_authenticated_for_an_int()
	{
		new LSCoreAuthContextEntity<int>
		{
			Type = LSCoreAuthEntityType.User,
		}.IsAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public void A_type_without_an_identifier_is_not_authenticated_for_a_guid()
	{
		new LSCoreAuthContextEntity<Guid>
		{
			Type = LSCoreAuthEntityType.User,
		}.IsAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public void A_type_without_an_identifier_is_not_authenticated_for_a_string()
	{
		new LSCoreAuthContextEntity<string>
		{
			Type = LSCoreAuthEntityType.User,
		}.IsAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public void The_default_identifier_of_a_value_type_is_left_unset()
	{
		var context = new LSCoreAuthContextEntity<long> { Type = LSCoreAuthEntityType.User };

		context.Identifier.ShouldBe(0);
		context.IsAuthenticated.ShouldBeFalse();
	}

	/// <summary>
	/// Assigning the identifier is what counts, not the value assigned: an entity whose key really
	/// is 0 must still authenticate.
	/// </summary>
	[Fact]
	public void An_explicitly_assigned_zero_identifier_counts_as_assigned()
	{
		var context = new LSCoreAuthContextEntity<long>
		{
			Type = LSCoreAuthEntityType.User,
			Identifier = 0,
		};

		context.IsAuthenticated.ShouldBeTrue();
	}

	[Fact]
	public void An_empty_guid_identifier_counts_as_assigned()
	{
		var context = new LSCoreAuthContextEntity<Guid>
		{
			Type = LSCoreAuthEntityType.User,
			Identifier = Guid.Empty,
		};

		context.IsAuthenticated.ShouldBeTrue();
	}

	[Fact]
	public void A_null_reference_identifier_does_not_count_as_assigned()
	{
		var context = new LSCoreAuthContextEntity<string>
		{
			Type = LSCoreAuthEntityType.User,
			Identifier = null,
		};

		context.IsAuthenticated.ShouldBeFalse();
	}

	/// <summary>
	/// Clearing the identifier must un-authenticate the context, or a middleware that resets it
	/// would leave a request authenticated with a stale key.
	/// </summary>
	[Fact]
	public void Clearing_a_reference_identifier_un_authenticates_the_context()
	{
		var context = new LSCoreAuthContextEntity<string>
		{
			Type = LSCoreAuthEntityType.User,
			Identifier = "user",
		};
		context.IsAuthenticated.ShouldBeTrue();

		context.Identifier = null;

		context.IsAuthenticated.ShouldBeFalse();
	}

	[Fact]
	public void A_key_authenticated_context_is_authenticated()
	{
		var context = new LSCoreAuthContextEntity<long>
		{
			Type = LSCoreAuthEntityType.Key,
			Identifier = 1,
		};

		context.IsAuthenticated.ShouldBeTrue();
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, false)]
	public void NotAuthenticated_is_the_exact_inverse_of_IsAuthenticated(
		bool setType,
		bool setIdentifier
	)
	{
		var context = new LSCoreAuthContextEntity<long>();
		if (setType)
			context.Type = LSCoreAuthEntityType.User;
		if (setIdentifier)
			context.Identifier = 42;

		context.NotAuthenticated.ShouldBe(!context.IsAuthenticated);
	}
}
