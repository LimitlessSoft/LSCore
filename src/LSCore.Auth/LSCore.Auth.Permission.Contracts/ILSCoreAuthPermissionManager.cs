namespace LSCore.Auth.Permission.Contracts;

public interface ILSCoreAuthPermissionManager<in TAuthEntityIdentifier, in TPermission>
	where TPermission : Enum
{
	/// <summary>
	/// Checks whether the identified entity holds the requested permissions.
	/// </summary>
	/// <param name="identifier">Identifier of the entity to check.</param>
	/// <param name="requireAll">
	/// When <c>true</c> every permission must be held; when <c>false</c> holding any one of them is enough.
	/// </param>
	/// <param name="permissions">Permissions to check.</param>
	/// <returns>
	/// <c>false</c> when the entity is unknown or when <paramref name="permissions"/> is null or empty,
	/// otherwise the result of the check.
	/// </returns>
	bool HasPermission(
		TAuthEntityIdentifier identifier,
		bool requireAll,
		params TPermission[] permissions
	);
}
