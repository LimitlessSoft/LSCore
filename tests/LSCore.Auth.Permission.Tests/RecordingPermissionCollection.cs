using System.Collections;

namespace LSCore.Auth.Permission.Tests;

/// <summary>
/// An <see cref="ICollection{T}"/> that records every <c>Contains</c> probe it is given, so a test
/// can assert which requested permissions the manager actually examined before returning.
/// </summary>
public sealed class RecordingPermissionCollection<TPermission>(params TPermission[] permissions)
	: ICollection<TPermission>
{
	private readonly List<TPermission> _permissions = [.. permissions];

	/// <summary>Every value <c>Contains</c> was called with, in order.</summary>
	public List<TPermission> Probes { get; } = [];

	public bool Contains(TPermission item)
	{
		Probes.Add(item);
		return _permissions.Contains(item);
	}

	public int Count => _permissions.Count;
	public bool IsReadOnly => false;

	public IEnumerator<TPermission> GetEnumerator() => _permissions.GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	public void Add(TPermission item) => _permissions.Add(item);

	public void Clear() => _permissions.Clear();

	public void CopyTo(TPermission[] array, int arrayIndex) =>
		_permissions.CopyTo(array, arrayIndex);

	public bool Remove(TPermission item) => _permissions.Remove(item);
}
