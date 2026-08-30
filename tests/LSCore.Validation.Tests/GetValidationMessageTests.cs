using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using LSCore.Common.Extensions;
using LSCore.Validation.Contracts;
using Shouldly;
using Xunit;

namespace LSCore.Validation.Tests;

/// <summary>
/// <c>Enum.GetValidationMessage()</c> reads <see cref="LSCoreValidationMessageAttribute" /> and
/// falls back to <c>ToString()</c>; the <c>params</c> overload pipes the result through
/// <c>string.Format</c>. No global state involved, so this class stays outside the GlobalState
/// collection.
/// </summary>
public class GetValidationMessageTests
{
	[Fact]
	public void GetValidationMessage_returns_the_attribute_description()
	{
		ValidationCode.NameRequired.GetValidationMessage().ShouldBe("Name is required.");
	}

	[Fact]
	public void GetValidationMessage_without_attribute_falls_back_to_the_member_name()
	{
		ValidationCode
			.NoAttribute.GetValidationMessage()
			.ShouldBe(nameof(ValidationCode.NoAttribute));
	}

	[Fact]
	public void GetValidationMessage_and_GetDescription_disagree_on_a_member_with_no_attribute()
	{
		// The two enum-description helpers in this repo are not interchangeable:
		// EnumExtensions.GetDescription throws where GetValidationMessage degrades to ToString().
		ValidationCode.NoAttribute.GetValidationMessage().ShouldBe("NoAttribute");
		Should.Throw<InvalidOperationException>(() => ValidationCode.NoAttribute.GetDescription());
	}

	[Fact]
	public void GetValidationMessage_for_an_undefined_value_returns_the_number()
	{
		((ValidationCode)999).GetValidationMessage().ShouldBe("999");
	}

	[Fact]
	public void GetValidationMessage_for_a_flags_combination_returns_the_comma_separated_names()
	{
		// A combination is not a field, so there is no attribute to read even though both
		// constituent members carry one.
		(FlagCode.Create | FlagCode.Update)
			.GetValidationMessage()
			.ShouldBe("Create, Update");
	}

	[Fact]
	public void LSCoreValidationMessageAttribute_is_a_DescriptionAttribute()
	{
		typeof(LSCoreValidationMessageAttribute)
			.IsAssignableTo(typeof(DescriptionAttribute))
			.ShouldBeTrue();

		// Which is why EnumExtensions.GetDescription, which looks for DescriptionAttribute, picks
		// up a message written with the validation-specific attribute.
		ValidationCode.NameRequired.GetDescription().ShouldBe("Name is required.");
		typeof(ValidationCode)
			.GetField(nameof(ValidationCode.NameRequired))!
			.GetCustomAttribute<DescriptionAttribute>()!
			.Description.ShouldBe("Name is required.");
	}

	[Theory]
	[InlineData(3, 10, "Value 3 is out of range, max is 10.")]
	[InlineData(0, 1, "Value 0 is out of range, max is 1.")]
	public void GetValidationMessage_formats_placeholders(int value, int max, string expected)
	{
		ValidationCode.OutOfRange.GetValidationMessage(value, max).ShouldBe(expected);
	}

	[Fact]
	public void GetValidationMessage_with_placeholder_and_no_args_throws()
	{
		// The no-args call has to be made against the params overload explicitly -- writing
		// `.GetValidationMessage()` binds to the other overload, which never formats.
		Should.Throw<FormatException>(() =>
			ValidationCode.OutOfRange.GetValidationMessage(Array.Empty<object?>())
		);
	}

	[Fact]
	public void GetValidationMessage_ignores_args_a_message_has_no_placeholder_for()
	{
		ValidationCode
			.NameRequired.GetValidationMessage("unused", 42)
			.ShouldBe("Name is required.");
	}

	[Fact]
	public void GetValidationMessage_with_unbalanced_braces_throws()
	{
		Should.Throw<FormatException>(() => ValidationCode.Unbalanced.GetValidationMessage(1));
	}

	[Fact]
	public void GetValidationMessage_renders_a_null_arg_as_an_empty_string()
	{
		ValidationCode.Single.GetValidationMessage([null]).ShouldBe("Given: ");
	}

	[Fact]
	public void GetValidationMessage_formats_under_the_current_culture()
	{
		// string.Format is called without an IFormatProvider, so the rendered message follows
		// whatever CultureInfo.CurrentCulture the request thread happens to have. Two identical
		// calls can therefore produce different response bodies.
		var original = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
			ValidationCode.Single.GetValidationMessage(1234.5m).ShouldBe("Given: 1234.5");

			CultureInfo.CurrentCulture = new CultureInfo("de-DE");
			ValidationCode.Single.GetValidationMessage(1234.5m).ShouldBe("Given: 1234,5");
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}

	[Fact]
	public void GetValidationMessage_formats_dates_under_the_current_culture()
	{
		var date = new DateTime(2024, 3, 9, 0, 0, 0, DateTimeKind.Unspecified);
		var original = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("en-US");
			var american = ValidationCode.Single.GetValidationMessage(date);

			CultureInfo.CurrentCulture = new CultureInfo("de-DE");
			var german = ValidationCode.Single.GetValidationMessage(date);

			american.ShouldNotBe(german);
			american.ShouldStartWith("Given: 3/9/2024");
			german.ShouldStartWith("Given: 09.03.2024");
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}
	}
}

public enum ValidationCode
{
	[LSCoreValidationMessage("Name is required.")]
	NameRequired,

	NoAttribute,

	[LSCoreValidationMessage("Value {0} is out of range, max is {1}.")]
	OutOfRange,

	[LSCoreValidationMessage("Given: {0}")]
	Single,

	[LSCoreValidationMessage("Unbalanced {")]
	Unbalanced,
}

[Flags]
public enum FlagCode
{
	None = 0,

	[LSCoreValidationMessage("Create is not allowed.")]
	Create = 1,

	[LSCoreValidationMessage("Update is not allowed.")]
	Update = 2,
}
