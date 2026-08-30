using System.ComponentModel;
using CsCheck;
using LSCore.Common.Extensions;
using Shouldly;
using Xunit;

namespace LSCore.PropertyTests;

/// <summary>
/// Laws relating the three <see cref="DefaultValueType"/> modes to each other and to
/// <see cref="EnumExtensions.GetDescription"/>, over defined members, undefined values and flag
/// combinations alike. Stating them as relations rather than as expected strings is what makes
/// them hold for values no example would think to try -- <c>(Documented)57</c>, say, or
/// <c>Combinable.First, Third</c>.
/// </summary>
public class EnumDescriptionProperties
{
	/// <summary>
	/// Every value the generators can produce, defined or not: the defined members, arbitrary
	/// numbers cast into the enum, and flag combinations that are not themselves members.
	/// </summary>
	private static readonly Gen<Enum> AnyValue = Gen.OneOf(
		Gen.Enum<Documented>().Select(x => (Enum)x),
		Gen.Int[-3, 60].Select(x => (Enum)(Documented)x),
		Gen.Enum<Combinable>().Select(x => (Enum)x),
		Gen.Int[0, 15].Select(x => (Enum)(Combinable)x),
		Gen.Int[0, 300].Select(x => (Enum)(SmallBacked)(byte)x)
	);

	/// <summary>
	/// <see cref="DefaultValueType.Self"/> never returns null and never throws, whatever the value
	/// is. This is the mode a UI binds to, so a null here is a rendered blank and an exception is
	/// a 500 on a page that only wanted a label.
	/// </summary>
	[Fact]
	public void Self_never_returns_null_and_never_throws()
	{
		AnyValue.Sample(
			value => value.GetDescriptionOrDefault(DefaultValueType.Self).ShouldNotBeNull(),
			iter: Iterations.Pure
		);
	}

	/// <summary>
	/// The three modes differ only in what they substitute for a missing description: they agree
	/// wherever one exists, and diverge only where <c>Null</c> yields null.
	/// </summary>
	[Fact]
	public void The_default_modes_differ_only_in_the_value_they_substitute()
	{
		AnyValue.Sample(
			value =>
			{
				var described = value.GetDescriptionOrDefault(DefaultValueType.Null);

				value
					.GetDescriptionOrDefault(DefaultValueType.Self)
					.ShouldBe(described ?? value.ToString());
				value
					.GetDescriptionOrDefault(DefaultValueType.Empty)
					.ShouldBe(described ?? string.Empty);
			},
			iter: Iterations.Pure
		);
	}

	/// <summary>
	/// <c>GetDescription</c> and <c>GetDescriptionOrDefault(Null)</c> are the same lookup, and the
	/// exception is exactly the case where the lookup came back empty. An explicitly empty
	/// <c>[Description("")]</c> is a description, not a missing one, and this is the property that
	/// keeps the <c>??</c> from being written as a null-or-empty check.
	/// </summary>
	[Fact]
	public void GetDescription_throws_exactly_when_the_lookup_finds_nothing()
	{
		AnyValue.Sample(
			value =>
			{
				var described = value.GetDescriptionOrDefault(DefaultValueType.Null);

				if (described is null)
					Should
						.Throw<InvalidOperationException>(() => value.GetDescription())
						.Message.ShouldBe(
							$"No DescriptionAttribute found on {value.GetType().Name}.{value}."
						);
				else
					value.GetDescription().ShouldBe(described);
			},
			iter: Iterations.Pure
		);
	}

	/// <summary>
	/// The lookup is memoised in a process-wide dictionary, so repeating it has to be a no-op.
	/// A cache keyed on the wrong thing would show up here as a second call disagreeing with the
	/// first -- including for the values that are never cached at all, the undefined ones and the
	/// flag combinations, which re-reflect on every call.
	/// </summary>
	[Fact]
	public void Repeating_a_lookup_returns_the_same_answer()
	{
		Gen.Select(AnyValue, Gen.Enum<DefaultValueType>())
			.Sample(
				(value, mode) =>
					value
						.GetDescriptionOrDefault(mode)
						.ShouldBe(value.GetDescriptionOrDefault(mode)),
				iter: Iterations.Pure
			);
	}

	private enum Documented
	{
		[Description("documented first")]
		First,

		[Description("documented second")]
		Second,

		/// <summary>An explicitly empty description is a description, not a missing one.</summary>
		[Description("")]
		Blank,

		Undescribed,
	}

	/// <summary>
	/// Flags, whose combinations have no field of their own to read an attribute from -- the
	/// lookup goes through <c>ToString()</c>, and <c>"First, Third"</c> is not a member name.
	/// </summary>
	[Flags]
	private enum Combinable
	{
		None = 0,

		[Description("first flag")]
		First = 1,

		[Description("second flag")]
		Second = 2,

		[Description("third flag")]
		Third = 4,
	}

	/// <summary>A narrower underlying type, where an out-of-range cast wraps rather than widens.</summary>
	private enum SmallBacked : byte
	{
		[Description("small zero")]
		Zero = 0,

		Untagged = 1,
	}
}
