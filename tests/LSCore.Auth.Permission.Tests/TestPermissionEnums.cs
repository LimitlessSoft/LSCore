namespace LSCore.Auth.Permission.Tests;

/// <summary>
/// A second permission enum, unrelated to <c>TestPermission</c>. Closed generic types are matched
/// by exact type, so this is what proves an applied
/// <c>LSCoreAuthPermissionAttribute&lt;TestPermission&gt;</c> is invisible to anything closed over
/// a different enum.
/// </summary>
public enum BillingPermission
{
	ViewInvoice,
	IssueRefund,
}

/// <summary>A <c>[Flags]</c> permission enum, for the combined-value tests.</summary>
[Flags]
public enum FlagsPermission
{
	None = 0,
	Read = 1,
	Write = 2,
	ReadWrite = Read | Write,
}
