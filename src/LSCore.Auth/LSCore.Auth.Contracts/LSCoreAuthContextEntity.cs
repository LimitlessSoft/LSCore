namespace LSCore.Auth.Contracts;

public class LSCoreAuthContextEntity<TEntityIdentifier>
{
	private TEntityIdentifier? _identifier;
	private bool _hasIdentifier;

	public bool NotAuthenticated => !IsAuthenticated;

	/// <summary>
	/// True once both <see cref="Type"/> and <see cref="Identifier"/> have been assigned.
	/// Assignment of the identifier is tracked explicitly rather than inferred from a null
	/// check, because <c>Identifier != null</c> is always true when
	/// <typeparamref name="TEntityIdentifier"/> is a value type such as <c>long</c> or
	/// <c>Guid</c>, which would make the check vacuous for the common entity identifier types.
	/// </summary>
	public bool IsAuthenticated => Type != null && _hasIdentifier;

	public LSCoreAuthEntityType? Type { get; set; }

	public TEntityIdentifier? Identifier
	{
		get => _identifier;
		set
		{
			_identifier = value;
			_hasIdentifier = value != null;
		}
	}
}
