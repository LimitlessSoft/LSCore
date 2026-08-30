using LSCore.DependencyInjection;
using LSCore.TestKit.GlobalState;
using LSCore.Validation.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace LSCore.Validation.Tests;

/// <summary>
/// Base for every test that calls <c>Validate()</c>. Resolution goes through
/// <see cref="Container.ServiceProvider" />, which is process-global mutable state, so these tests
/// must live in the non-parallel GlobalState collection -- hence
/// <see cref="GlobalStateTestBase" />.
///
/// <para>
/// <see cref="Register" /> mirrors what the DI scanner does: it registers the validator against
/// its closed <c>LSCoreValidatorBase&lt;T&gt;</c> base type as a singleton, which is the only
/// service type <c>Validate()</c> ever asks for.
/// </para>
/// </summary>
public abstract class ValidationTestBase : GlobalStateTestBase
{
	private ServiceProvider? _provider;

	/// <summary>Registers validators and publishes the provider the way UseLSCoreDependencyInjection does.</summary>
	protected void Register(params object[] validators)
	{
		_provider?.Dispose();

		var services = new ServiceCollection();

		foreach (var validator in validators)
			services.AddSingleton(ClosedValidatorBaseOf(validator.GetType()), validator);

		_provider = services.BuildServiceProvider();
		Container.ServiceProvider = _provider;
	}

	/// <summary>Publishes a provider that knows about no validators at all.</summary>
	protected void RegisterNothing() => Register();

	private static Type ClosedValidatorBaseOf(Type validatorType)
	{
		for (var type = validatorType.BaseType; type != null; type = type.BaseType)
			if (
				type.IsGenericType
				&& type.GetGenericTypeDefinition() == typeof(LSCoreValidatorBase<>)
			)
				return type;

		throw new InvalidOperationException(
			$"{validatorType} does not derive from LSCoreValidatorBase<>."
		);
	}

	public override void Dispose()
	{
		_provider?.Dispose();
		base.Dispose();
	}
}
