using LSCore.DependencyInjection;
using LSCore.Exceptions;
using Newtonsoft.Json;

namespace LSCore.Validation.Domain;

public static class Extensions
{
	public static void Validate<T>(this T sender)
		where T : class
	{
		if (Container.ServiceProvider == null)
			throw new InvalidOperationException(
				"To be able to use Validate method, you must call IHost.UseLSCoreDependencyInjection() as first method after you build application."
			);

		var validator = (LSCoreValidatorBase<T>?)
			Container.ServiceProvider.GetService(typeof(LSCoreValidatorBase<T>));
		if (validator == null)
			throw new InvalidOperationException(
				$"No validator registered for {typeof(T).FullName}. "
					+ $"Ensure a class deriving from LSCoreValidatorBase<{typeof(T).Name}> exists in a scanned assembly."
			);

		var validationResult = validator.Validate(sender);
		if (!validationResult.IsValid)
			throw new LSCoreBadRequestException(
				JsonConvert.SerializeObject(validationResult.Errors)
			);
	}
}
