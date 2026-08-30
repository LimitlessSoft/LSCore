using LSCore.Auth.Contracts;

namespace LSCore.Auth.UserPass.Contracts;

public interface ILSCoreAuthUserPassManager<in TEntityIdentifier>
{
	/// <summary>
	/// Verifies the credentials and issues a new access/refresh token pair.
	/// </summary>
	LSCoreJwt Authenticate(TEntityIdentifier identifier, string password);

	/// <summary>
	/// Exchanges a valid, non-revoked refresh token for a new access/refresh token pair.
	/// The presented refresh token is rotated, so it cannot be used a second time.
	/// </summary>
	LSCoreJwt Refresh(string refreshToken);

	/// <summary>
	/// Revokes the entity's refresh token, so it can no longer be exchanged for a new pair.
	/// </summary>
	void RevokeRefreshToken(TEntityIdentifier identifier);
}
