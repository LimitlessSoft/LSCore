using LSCore.Auth.Contracts;
using LSCore.Auth.Key.Contracts;
using LSCore.Auth.Permission.Contracts;
using LSCore.Auth.Role.Contracts;
using LSCore.Auth.UserPass.Contracts;

namespace LSCore.TestKit.Auth;

/// <summary>
/// An <see cref="ILSCoreAuthKeyProvider"/> over a fixed set of keys, counting its calls so a test
/// can assert the middleware consults it exactly once -- or not at all, on the short-circuit
/// paths.
/// </summary>
public sealed class FakeAuthKeyProvider(params string[] validKeys) : ILSCoreAuthKeyProvider
{
	private readonly HashSet<string> _validKeys = [.. validKeys];

	/// <summary>Every key the provider was asked about, in order. A null entry is a real null argument.</summary>
	public List<string?> ReceivedKeys { get; } = [];

	public int CallCount => ReceivedKeys.Count;

	public bool IsValidKey(string key)
	{
		ReceivedKeys.Add(key);
		return _validKeys.Contains(key);
	}
}

/// <summary>
/// A provider that dereferences its argument without a null check, the way a consumer's own
/// implementation naturally would. Use it to pin what happens when the middleware passes a key it
/// never validated.
/// </summary>
public sealed class NullUnsafeAuthKeyProvider(string validKey) : ILSCoreAuthKeyProvider
{
	public bool IsValidKey(string key) => key.Length > 0 && key == validKey;
}

/// <summary>An <see cref="ILSCoreAuthKeyProvider"/> that throws, for the error-propagation paths.</summary>
public sealed class ThrowingAuthKeyProvider(Exception? exception = null) : ILSCoreAuthKeyProvider
{
	private readonly Exception _exception =
		exception ?? new InvalidOperationException("provider failed");

	public bool IsValidKey(string key) => throw _exception;
}

public sealed class FakeUserPassEntity<TIdentifier> : ILSCoreAuthUserPassEntity<TIdentifier>
{
	public required TIdentifier Identifier { get; init; }
	public required string Password { get; set; }
	public string? RefreshToken { get; set; }
}

/// <summary>
/// An in-memory <see cref="ILSCoreAuthUserPassIdentityEntityRepository{T}"/>. Records lookups and
/// refresh-token writes, which is what the authenticate and refresh flows are asserted against.
/// </summary>
public sealed class FakeUserPassRepository<TIdentifier>
	: ILSCoreAuthUserPassIdentityEntityRepository<TIdentifier>
	where TIdentifier : notnull
{
	private readonly Dictionary<TIdentifier, FakeUserPassEntity<TIdentifier>> _entities = [];

	public List<TIdentifier> Lookups { get; } = [];
	public List<(TIdentifier Identifier, string? RefreshToken)> RefreshTokenWrites { get; } = [];

	public FakeUserPassRepository<TIdentifier> With(
		TIdentifier identifier,
		string password,
		string? refreshToken = null
	)
	{
		_entities[identifier] = new FakeUserPassEntity<TIdentifier>
		{
			Identifier = identifier,
			Password = password,
			RefreshToken = refreshToken,
		};
		return this;
	}

	public ILSCoreAuthUserPassEntity<TIdentifier>? GetOrDefault(TIdentifier identifier)
	{
		Lookups.Add(identifier);
		return _entities.GetValueOrDefault(identifier);
	}

	public void SetRefreshToken(TIdentifier entityIdentifier, string? refreshToken)
	{
		RefreshTokenWrites.Add((entityIdentifier, refreshToken));
		if (_entities.TryGetValue(entityIdentifier, out var entity))
			entity.RefreshToken = refreshToken;
	}
}

public sealed class FakePermissionEntity<TIdentifier, TPermission>
	: ILSCoreAuthPermissionEntity<TIdentifier, TPermission>
	where TPermission : Enum
{
	public required TIdentifier Identifier { get; init; }
	public required ICollection<TPermission> Permissions { get; set; }
}

/// <summary>
/// In-memory permission repository. <see cref="Lookups"/> is what proves the manager queries it
/// exactly once regardless of how many permissions are being checked.
/// </summary>
public sealed class FakePermissionRepository<TIdentifier, TPermission>
	: ILSCoreAuthPermissionIdentityEntityRepository<TIdentifier, TPermission>
	where TIdentifier : notnull
	where TPermission : Enum
{
	private readonly Dictionary<
		TIdentifier,
		FakePermissionEntity<TIdentifier, TPermission>
	> _entities = [];

	public List<TIdentifier> Lookups { get; } = [];

	public FakePermissionRepository<TIdentifier, TPermission> With(
		TIdentifier identifier,
		params TPermission[] permissions
	) => With(identifier, (ICollection<TPermission>)permissions.ToList());

	/// <summary>
	/// Registers an entity with an arbitrary permission collection, including a null one -- the
	/// manager's behaviour for a null collection is worth pinning.
	/// </summary>
	public FakePermissionRepository<TIdentifier, TPermission> With(
		TIdentifier identifier,
		ICollection<TPermission> permissions
	)
	{
		_entities[identifier] = new FakePermissionEntity<TIdentifier, TPermission>
		{
			Identifier = identifier,
			Permissions = permissions,
		};
		return this;
	}

	public ILSCoreAuthPermissionEntity<TIdentifier, TPermission>? GetOrDefault(
		TIdentifier identifier
	)
	{
		Lookups.Add(identifier);
		return _entities.GetValueOrDefault(identifier);
	}
}

public sealed class FakeRoleEntity<TIdentifier, TRole> : ILSCoreAuthRoleEntity<TIdentifier, TRole>
	where TRole : Enum
{
	public required TIdentifier Identifier { get; init; }
	public required TRole Role { get; set; }
}

/// <summary>In-memory role repository, counting lookups the same way.</summary>
public sealed class FakeRoleRepository<TIdentifier, TRole>
	: ILSCoreAuthRoleIdentityEntityRepository<TIdentifier, TRole>
	where TIdentifier : notnull
	where TRole : Enum
{
	private readonly Dictionary<TIdentifier, FakeRoleEntity<TIdentifier, TRole>> _entities = [];

	public List<TIdentifier> Lookups { get; } = [];

	public FakeRoleRepository<TIdentifier, TRole> With(TIdentifier identifier, TRole role)
	{
		_entities[identifier] = new FakeRoleEntity<TIdentifier, TRole>
		{
			Identifier = identifier,
			Role = role,
		};
		return this;
	}

	public ILSCoreAuthRoleEntity<TIdentifier, TRole>? GetOrDefault(TIdentifier identifier)
	{
		Lookups.Add(identifier);
		return _entities.GetValueOrDefault(identifier);
	}
}

/// <summary>Permission and role enums for tests that do not need domain-specific ones.</summary>
public enum TestPermission
{
	Read,
	Write,
	Delete,
	Admin,
}

public enum TestRole
{
	Guest,
	User,
	Manager,
	Admin,
}
