using System.Reflection;

namespace LSCore.DependencyInjection;

public class LSCoreDependencyInjectionScanningOptions
{
	/// <summary>
	/// By default, the scanner will use default conventions to scan the assemblies.
	/// Default conventions mean that the scanner will scan all classes that have interfaces with the same name prefixed with <c>I</c>.
	/// Disable this if you want to use your own conventions.
	/// Default: true
	/// </summary>
	public void DisableDefaultConventions() => Constants.WithDefaultConventions = false;

	/// <summary>
	/// By default, the scanner will include the calling assembly as part of the scanning process.
	/// Disable this if you want to exclude the calling assembly.
	/// </summary>
	public void DisableCallingAssembly() => Constants.IncludeCallingAssembly = false;

	/// <summary>
	/// By default, the scanner will include classes implementing <c>ILSCoreMapper&lt;TSource, TDestination&gt;</c> as part of the scanning process.
	/// Mappers are in form of <c>YourDtoMapper : ILSCoreMapper&lt;SourceClass, YourDto&gt;</c>.
	/// Mappers are used to map the source class to the dto class with the <c>source.ToMapped&lt;SourceClass, YourDto&gt;()</c> extension from <c>LSCore.Mapper.Domain</c>.
	/// </summary>
	public void DisableLSCoreDtoMappers() => Constants.IncludeLSCoreMappers = false;

	/// <summary>
	/// By default, the scanner will include classes inheriting LSCoreValidatorBase as part of the scanning process.
	/// Validators are used to validate object properties against the rules defined in the validator class.
	/// Validators are in form of <c>YourClassValidator : LSCoreValidatorBase&lt;YourClass&gt;</c>.
	/// To validate an object, call the <c>object.Validate()</c> extension from <c>LSCore.Validation.Domain</c>.
	/// If validation fails, <c>LSCoreBadRequestException</c> will be thrown.
	/// <c>LSCoreExceptionsHandleMiddleware</c> (<c>app.UseLSCoreExceptionsHandler()</c>) turns it into a 400.
	/// </summary>
	public void DisableLSCoreValidators() => Constants.IncludeLSCoreValidators = false;

	/// <summary>
	/// Define a predicate to filter the assemblies and executables that will be scanned.
	/// The predicate replaces the default rule (scan all assemblies whose name starts with the project root name); it is not combined with it.
	/// </summary>
	/// <param name="predicate"></param>
	public void SetShouldScanAssemblyPredicate(Func<Assembly, bool> predicate) =>
		Constants.ShouldScanAssemblyPredicate = predicate;
}
