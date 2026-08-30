namespace LSCore.Repository.Contracts;

/// <summary>
/// Supplies the identifier of the user a repository write is being performed on behalf of, so
/// <see cref="ILSCoreEntity.CreatedBy"/> and <see cref="ILSCoreEntity.UpdatedBy"/> can be
/// maintained automatically the same way <see cref="ILSCoreEntity.CreatedAt"/> and
/// <see cref="ILSCoreEntity.UpdatedAt"/> are.
/// <para>
/// The repository layer has no notion of authentication, so an implementation is what connects
/// the two. When using LSCore.Auth, an implementation is a few lines over the scoped
/// <c>LSCoreAuthContextEntity&lt;long&gt;</c>:
/// </para>
/// <code>
/// public class CurrentUserProvider(LSCoreAuthContextEntity&lt;long&gt; authContext)
///     : ILSCoreCurrentUserProvider
/// {
///     public long? CurrentUserId =&gt; authContext.IsAuthenticated ? authContext.Identifier : null;
/// }
/// </code>
/// </summary>
public interface ILSCoreCurrentUserProvider
{
	/// <summary>
	/// The current user's identifier, or <see langword="null"/> when there is none -- an
	/// unauthenticated request, or a background job running outside any user context. When it is
	/// <see langword="null"/> the repository leaves the audit fields untouched.
	/// </summary>
	long? CurrentUserId { get; }
}
