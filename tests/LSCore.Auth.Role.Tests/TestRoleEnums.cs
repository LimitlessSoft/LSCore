namespace LSCore.Auth.Role.Tests;

/// <summary>
/// A second role enum, unrelated to <c>TestRole</c>. Role attributes are closed generic types and
/// endpoint metadata is matched by exact type, so an attribute over this enum is invisible to a
/// middleware closed over <c>TestRole</c>.
/// </summary>
public enum AuditRole
{
	Reader,
	Auditor,
}

/// <summary>A <c>[Flags]</c> role enum, for the combined-value tests.</summary>
[Flags]
public enum FlagsRole
{
	None = 0,
	Reader = 1,
	Writer = 2,
	ReaderWriter = Reader | Writer,
}
