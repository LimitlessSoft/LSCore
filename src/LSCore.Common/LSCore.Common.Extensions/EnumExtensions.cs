using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;

namespace LSCore.Common.Extensions;

public static class EnumExtensions
{
	private static readonly ConcurrentDictionary<(Type Type, string Name), string?> Descriptions =
		new();

	/// <summary>
	/// Returns the description of the enum contained in the DescriptionAttribute
	/// </summary>
	/// <param name="value"></param>
	/// <returns>The value of the DescriptionAttribute applied to the enum member</returns>
	/// <exception cref="InvalidOperationException">
	/// No DescriptionAttribute could be resolved for <paramref name="value" />. This happens when the
	/// member carries no DescriptionAttribute, when <paramref name="value" /> is not a defined member
	/// of its enum type, and for any combination of flags that is not itself a named member, since a
	/// combination such as <c>A | B</c> has no single field to read the attribute from.
	/// </exception>
	public static string GetDescription(this Enum value) =>
		value.GetDescriptionOrDefault(DefaultValueType.Null)
		?? throw new InvalidOperationException(
			$"No DescriptionAttribute found on {value.GetType().Name}.{value}."
		);

	/// <summary>
	/// Returns the description of the enum contained in the DescriptionAttribute or default value
	/// </summary>
	/// <param name="value"></param>
	/// <param name="defaultValueType">
	/// The value to return when no DescriptionAttribute can be resolved: <c>null</c>, an empty string,
	/// or <see cref="object.ToString" /> of the value itself.
	/// </param>
	/// <returns>
	/// The value of the DescriptionAttribute applied to the enum member, or the requested default. The
	/// default is also returned when <paramref name="value" /> is not a defined member of its enum
	/// type, and for any combination of flags that is not itself a named member, since a combination
	/// such as <c>A | B</c> has no single field to read the attribute from. Note that
	/// <see cref="DefaultValueType.Self" /> then yields the raw <see cref="object.ToString" /> of the
	/// value, for example <c>"999"</c> or <c>"A, B"</c>, which is not a member name.
	/// </returns>
	public static string? GetDescriptionOrDefault(
		this Enum value,
		DefaultValueType defaultValueType
	)
	{
		var description = GetDescriptionOrNull(value);

		return description switch
		{
			null when defaultValueType == DefaultValueType.Self => value.ToString(),
			null when defaultValueType == DefaultValueType.Empty => string.Empty,
			_ => description,
		};
	}

	private static string? GetDescriptionOrNull(Enum value)
	{
		var type = value.GetType();
		var name = value.ToString();

		if (Descriptions.TryGetValue((type, name), out var cached))
			return cached;

		var field = type.GetField(name);

		if (field is null)
			return null;

		var description = field.GetCustomAttribute<DescriptionAttribute>()?.Description;
		Descriptions.TryAdd((type, name), description);

		return description;
	}
}
