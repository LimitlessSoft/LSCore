namespace LSCore.Auth.Role.Contracts;

public interface ILSCoreAuthRoleManager<in TAuthEntityIdentifier, in TRole>
	where TRole : Enum
{
	/// <summary>
	/// Checks whether the identified entity is in any of the given roles.
	/// </summary>
	/// <param name="identifier">Identifier of the entity to check.</param>
	/// <param name="role">Roles to check against.</param>
	/// <returns>
	/// <c>false</c> when the entity is unknown or when <paramref name="role"/> is null or empty,
	/// otherwise whether the entity's role is one of them.
	/// </returns>
	bool IsInRole(TAuthEntityIdentifier identifier, params TRole[] role);
}
