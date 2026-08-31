using System.ComponentModel;
using LSCore.Validation.Contracts;

namespace LSCore.Common.Tests;

/// <summary>
/// The enums the <c>EnumExtensions</c> suites resolve descriptions from. Every sharp edge the
/// extension has is reachable from one of these: a member with a description, one without, one
/// with an explicitly empty description, a derived attribute, flags, aliases and the three
/// unusual underlying types.
/// </summary>
public enum Perm
{
	[Description("Can read")]
	Read = 1,

	Write = 2,

	[Description("")]
	Execute = 3,

	// LSCoreValidationMessageAttribute derives from DescriptionAttribute, so the validation
	// module's messages are visible here too. Nothing declares that coupling; it falls out of
	// GetCustomAttribute<T> matching derived types.
	[LSCoreValidationMessage("Delete is not allowed")]
	Delete = 4,
}

[Flags]
public enum Access
{
	None = 0,

	[Description("Alpha")]
	A = 1,

	[Description("Beta")]
	B = 2,

	C = 4,
}

// First and Second are the same value, so they are indistinguishable once boxed as an Enum.
public enum Alias
{
	[Description("First")]
	First = 1,

	[Description("Second")]
	Second = 1,
}

// A plain DescriptionAttribute alongside a derived one. DescriptionAttribute is not
// AllowMultiple, but two *different* types both satisfy GetCustomAttribute<DescriptionAttribute>.
public enum Ambiguous
{
	[Description("plain")]
	[LSCoreValidationMessage("validation")]
	Both = 1,
}

public enum ByteBacked : byte
{
	[Description("Two hundred")]
	Max = 200,
}

public enum LongBacked : long
{
	[Description("Very large")]
	Max = long.MaxValue,
}

public enum SByteBacked : sbyte
{
	[Description("Very small")]
	Min = sbyte.MinValue,
}
