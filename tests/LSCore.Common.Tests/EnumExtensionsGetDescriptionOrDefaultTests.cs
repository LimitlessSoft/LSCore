using System.Reflection;
using LSCore.Common.Extensions;
using Shouldly;
using Xunit;

namespace LSCore.Common.Tests;

public class EnumExtensionsGetDescriptionOrDefaultTests
{
	[Theory]
	[InlineData(DefaultValueType.Null)]
	[InlineData(DefaultValueType.Empty)]
	[InlineData(DefaultValueType.Self)]
	public void GetDescriptionOrDefault_member_has_a_description_returns_it_in_every_default_mode(
		DefaultValueType defaultValueType
	) => Perm.Read.GetDescriptionOrDefault(defaultValueType).ShouldBe("Can read");

	[Theory]
	[InlineData(DefaultValueType.Null, null)]
	[InlineData(DefaultValueType.Empty, "")]
	[InlineData(DefaultValueType.Self, "Write")]
	public void GetDescriptionOrDefault_member_has_no_attribute_returns_the_requested_default(
		DefaultValueType defaultValueType,
		string? expected
	) => Perm.Write.GetDescriptionOrDefault(defaultValueType).ShouldBe(expected);

	[Theory]
	[InlineData(DefaultValueType.Null)]
	[InlineData(DefaultValueType.Empty)]
	[InlineData(DefaultValueType.Self)]
	public void GetDescriptionOrDefault_description_is_explicitly_empty_returns_empty_string(
		DefaultValueType defaultValueType
	) => Perm.Execute.GetDescriptionOrDefault(defaultValueType).ShouldBe(string.Empty);

	[Fact]
	public void GetDescriptionOrDefault_explicit_empty_description_is_distinguishable_from_no_attribute()
	{
		// Only Self separates the two: an attribute holding "" is a real result and short-circuits
		// the default, while a missing attribute falls through to the member name.
		Perm.Execute.GetDescriptionOrDefault(DefaultValueType.Self).ShouldBe(string.Empty);
		Perm.Write.GetDescriptionOrDefault(DefaultValueType.Self).ShouldBe(nameof(Perm.Write));
	}

	[Theory]
	[InlineData(DefaultValueType.Null, null)]
	[InlineData(DefaultValueType.Empty, "")]
	[InlineData(DefaultValueType.Self, "999")]
	public void GetDescriptionOrDefault_value_is_not_a_defined_member_returns_the_requested_default(
		DefaultValueType defaultValueType,
		string? expected
	) =>
		// Self is the sharp edge: there is no field named "999", so ToString() hands back the
		// number and it leaks out looking exactly like a member name. Anything rendering Self
		// straight into a UI shows "999".
		((Perm)999)
			.GetDescriptionOrDefault(defaultValueType)
			.ShouldBe(expected);

	[Theory]
	[InlineData(DefaultValueType.Null, null)]
	[InlineData(DefaultValueType.Empty, "")]
	[InlineData(DefaultValueType.Self, "A, B")]
	public void GetDescriptionOrDefault_flags_combination_never_resolves_a_description(
		DefaultValueType defaultValueType,
		string? expected
	) =>
		// A combination has no field of its own -- ToString() is "A, B" and GetField("A, B") is
		// always null -- so a composite flags value can never carry a description, however
		// thoroughly its individual members are attributed.
		(Access.A | Access.B)
			.GetDescriptionOrDefault(defaultValueType)
			.ShouldBe(expected);

	[Fact]
	public void GetDescriptionOrDefault_single_flag_member_resolves_normally() =>
		Access.A.GetDescriptionOrDefault(DefaultValueType.Null).ShouldBe("Alpha");

	[Fact]
	public void GetDescriptionOrDefault_zero_flag_member_is_treated_as_an_ordinary_member() =>
		Access.None.GetDescriptionOrDefault(DefaultValueType.Self).ShouldBe(nameof(Access.None));

	[Fact]
	public void GetDescriptionOrDefault_aliased_members_resolve_through_the_name_ToString_picks()
	{
		// Two members share the value 1, so they are the same value at runtime. ToString() picks
		// the first declared name and the lookup follows it, which makes Second's description
		// unreachable -- asking for Second returns First's.
		((Alias)1)
			.ToString()
			.ShouldBe(nameof(Alias.First));
		Alias.Second.GetDescriptionOrDefault(DefaultValueType.Null).ShouldBe("First");
	}

	[Fact]
	public void GetDescriptionOrDefault_undefined_default_value_type_behaves_like_Null() =>
		// Neither guarded switch arm matches, so an out-of-range DefaultValueType falls into the
		// discard arm and returns the (null) description rather than throwing.
		Perm.Write.GetDescriptionOrDefault((DefaultValueType)99).ShouldBeNull();

	[Fact]
	public void GetDescriptionOrDefault_undefined_default_value_type_still_returns_a_present_description() =>
		Perm.Read.GetDescriptionOrDefault((DefaultValueType)99).ShouldBe("Can read");

	public static TheoryData<Enum, string> UnderlyingTypes =>
		new()
		{
			{ ByteBacked.Max, "Two hundred" },
			{ LongBacked.Max, "Very large" },
			{ SByteBacked.Min, "Very small" },
		};

	[Theory]
	[MemberData(nameof(UnderlyingTypes))]
	public void GetDescriptionOrDefault_resolves_across_underlying_types(
		Enum value,
		string expected
	) => value.GetDescriptionOrDefault(DefaultValueType.Null).ShouldBe(expected);

	[Fact]
	public void GetDescriptionOrDefault_reads_LSCoreValidationMessageAttribute_as_a_description() =>
		// Cross-module interop: LSCoreValidationMessageAttribute : DescriptionAttribute, and
		// GetCustomAttribute<T> matches derived types, so a validation message doubles as an
		// enum description without LSCore.Common knowing LSCore.Validation exists.
		Perm
			.Delete.GetDescriptionOrDefault(DefaultValueType.Null)
			.ShouldBe("Delete is not allowed");

	[Fact]
	public void GetDescriptionOrDefault_member_carrying_two_description_attributes_throws()
	{
		// Documenting a wart. A plain [Description] plus a derived [LSCoreValidationMessage] on the
		// same member compiles -- AllowMultiple is checked per attribute type, and these are two
		// types -- but GetCustomAttribute<DescriptionAttribute> then cannot choose between them.
		// Neither overload guards it, so the caller gets a reflection exception, not a description.
		Should.Throw<AmbiguousMatchException>(() =>
			Ambiguous.Both.GetDescriptionOrDefault(DefaultValueType.Null)
		);
	}
}
