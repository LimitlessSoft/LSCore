namespace LSCore.Auth.Contracts.Constants;

public static class LSCoreAuthClaims
{
	public const string Identifier = "ls:identifier";

	/// <summary>
	/// Claim carrying the type of the token, so an access token can never be mistaken
	/// for a refresh token and vice versa. Values are defined in <see cref="LSCoreAuthTokenTypes"/>.
	/// </summary>
	public const string TokenType = "ls:token_type";
}
