using FluentValidation;
using LSCore.Validation.Domain;

namespace LSCore.DependencyInjection.Tests.Fixtures;

public class SimpleRequest
{
	public string? Name { get; set; }
}

public class SimpleRequestValidator : LSCoreValidatorBase<SimpleRequest>
{
	public SimpleRequestValidator() => RuleFor(x => x.Name).NotEmpty();
}

public class InheritedRequest;

public class InheritedRequestValidator : LSCoreValidatorBase<InheritedRequest>;

/// <summary>A grandchild: the base-chain walk has to step over <see cref="InheritedRequestValidator"/>.</summary>
public class SpecialInheritedRequestValidator : InheritedRequestValidator;

public class ShimRequest;

/// <summary>Its mangled name contains <c>LSCoreValidatorBase</c>, which is all the scanner checks.</summary>
public class ExtendedLSCoreValidatorBaseShim<T> : LSCoreValidatorBase<T>
	where T : class;

public class ShimRequestValidator : ExtendedLSCoreValidatorBaseShim<ShimRequest>;

public class OpenValidatorRequest;

public class OpenValidator<T> : LSCoreValidatorBase<T>
	where T : class;

public class AbstractRequest;

public abstract class AbstractRequestValidator : LSCoreValidatorBase<AbstractRequest>;

public class DeepRoot;

public class DeepMiddle : DeepRoot;

public class DeepLeaf : DeepMiddle;
