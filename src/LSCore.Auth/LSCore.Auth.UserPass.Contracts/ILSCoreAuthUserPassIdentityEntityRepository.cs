namespace LSCore.Auth.UserPass.Contracts;

public interface ILSCoreAuthUserPassIdentityEntityRepository<TEntityIdentifier>
{
	ILSCoreAuthUserPassEntity<TEntityIdentifier>? GetOrDefault(TEntityIdentifier identifier);

	/// <summary>
	/// Persists the refresh token currently valid for the entity, replacing any previous one.
	/// A <see langword="null"/> value revokes the entity's refresh token.
	/// </summary>
	void SetRefreshToken(TEntityIdentifier entityIdentifier, string? refreshToken);
}
