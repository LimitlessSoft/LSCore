using System.Reflection;
using LSCore.Common.Extensions;
using Shouldly;
using Xunit;

namespace LSCore.Common.Tests;

public class EnumExtensionsGetDescriptionTests
{
	[Fact]
	public void GetDescription_member_has_a_description_returns_it() =>
		Perm.Read.GetDescription().ShouldBe("Can read");

	[Fact]
	public void GetDescription_member_has_no_attribute_throws_InvalidOperationException() =>
		Should
			.Throw<InvalidOperationException>(() => Perm.Write.GetDescription())
			.Message.ShouldBe("No DescriptionAttribute found on Perm.Write.");

	[Fact]
	public void GetDescription_value_is_not_a_defined_member_throws_InvalidOperationException() =>
		Should
			.Throw<InvalidOperationException>(() => ((Perm)999).GetDescription())
			.Message.ShouldBe("No DescriptionAttribute found on Perm.999.");

	[Fact]
	public void GetDescription_flags_combination_throws_InvalidOperationException() =>
		Should
			.Throw<InvalidOperationException>(() => (Access.A | Access.B).GetDescription())
			.Message.ShouldBe("No DescriptionAttribute found on Access.A, B.");

	[Fact]
	public void GetDescription_description_is_explicitly_empty_returns_empty_string_and_does_not_throw() =>
		// The ?? only fires on null, so an attribute holding "" is a legitimate result and is not
		// mistaken for a missing attribute.
		Perm.Execute.GetDescription().ShouldBe(string.Empty);

	[Fact]
	public void GetDescription_reads_LSCoreValidationMessageAttribute_as_a_description() =>
		Perm.Delete.GetDescription().ShouldBe("Delete is not allowed");

	[Fact]
	public void GetDescription_member_carrying_two_description_attributes_throws_AmbiguousMatchException() =>
		// See the matching GetDescriptionOrDefault test: the reflection exception escapes before
		// the null-coalescing operator ever gets a chance to translate it.
		Should.Throw<AmbiguousMatchException>(() => Ambiguous.Both.GetDescription());
}
