using LSCore.Auth.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Role.Contracts;

namespace LSCore.TestKit.Http;

/// <summary>
/// Builds the attribute instances the auth middleware looks for in
/// <c>context.GetEndpoint()?.Metadata</c>, so a test endpoint can be marked the way a controller
/// action would be. Pass the result as <c>metadata</c> to
/// <see cref="MiddlewarePipelineBuilder.MapGet"/>.
/// </summary>
public static class AuthEndpointMetadata
{
	/// <summary>Plain <c>[LSCoreAuth]</c>: authentication required, nothing more.</summary>
	public static LSCoreAuthAttribute Auth() => new();

	/// <summary>
	/// <c>[LSCoreAuthPermission&lt;T&gt;]</c>. <paramref name="requireAll"/> defaults to the
	/// attribute's own default of <c>true</c>.
	/// </summary>
	public static LSCoreAuthPermissionAttribute<TPermission> Permission<TPermission>(
		bool requireAll = true,
		params TPermission[] permissions
	)
		where TPermission : Enum => new(requireAll, permissions);

	/// <summary><c>[LSCoreAuthRole&lt;T&gt;]</c>.</summary>
	public static LSCoreAuthRoleAttribute<TRole> Role<TRole>(params TRole[] roles)
		where TRole : Enum => new(roles);
}
