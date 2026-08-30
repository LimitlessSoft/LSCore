namespace LSCore.Auth.Contracts.Constants;

/// <summary>
/// Values of the <see cref="LSCoreAuthClaims.TokenType"/> claim.
/// </summary>
public static class LSCoreAuthTokenTypes
{
	/// <summary>
	/// Token accepted as a bearer credential on guarded endpoints.
	/// </summary>
	public const string Access = "access";

	/// <summary>
	/// Token accepted only when exchanged for a new pair. Never accepted as a bearer credential.
	/// </summary>
	public const string Refresh = "refresh";
}
