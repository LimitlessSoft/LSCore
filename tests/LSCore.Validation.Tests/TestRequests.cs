using FluentValidation;
using LSCore.Validation.Domain;

namespace LSCore.Validation.Tests;

/// <summary>
/// Request types and validators shared by the tests. Every request type has at most one
/// validator, because the scanner registers <c>LSCoreValidatorBase&lt;T&gt;</c> as a singleton and
/// a second validator for the same T would silently win the lookup.
/// </summary>
public class SimpleRequest
{
	public string? Name { get; set; }
	public int Age { get; set; }
}

public class SimpleRequestValidator : LSCoreValidatorBase<SimpleRequest>
{
	public SimpleRequestValidator()
	{
		RuleFor(x => x.Name).NotEmpty();
		RuleFor(x => x.Age).GreaterThan(0);
	}
}

public class MultiFailureRequest
{
	public string? Name { get; set; }
}

public class MultiFailureRequestValidator : LSCoreValidatorBase<MultiFailureRequest>
{
	public MultiFailureRequestValidator()
	{
		RuleFor(x => x.Name).NotEmpty();
		RuleFor(x => x.Name).MinimumLength(5);
		RuleFor(x => x.Name).Must(x => x == "expected").WithMessage("Name must be 'expected'.");
	}
}

public class NoRulesRequest
{
	public string? Anything { get; set; }
}

public class NoRulesRequestValidator : LSCoreValidatorBase<NoRulesRequest> { }

public class CustomMessageRequest
{
	public string? Value { get; set; }
}

public class CustomMessageRequestValidator : LSCoreValidatorBase<CustomMessageRequest>
{
	public const string Message = "Ovo polje je obavezno — {not a placeholder}?";

	public CustomMessageRequestValidator() => RuleFor(x => x.Value).NotEmpty().WithMessage(Message);
}

public class CredentialsRequest
{
	public string? Password { get; set; }
}

public class CredentialsRequestValidator : LSCoreValidatorBase<CredentialsRequest>
{
	public CredentialsRequestValidator() => RuleFor(x => x.Password).MinimumLength(12);
}

/// <summary>A node that points at itself, to drive Newtonsoft into a reference loop.</summary>
public class CyclicNode
{
	public CyclicNode? Next { get; set; }
}

public class CyclicRequest
{
	public CyclicNode? Node { get; set; }
}

public class CyclicRequestValidator : LSCoreValidatorBase<CyclicRequest>
{
	public CyclicRequestValidator() => RuleFor(x => x.Node).Must(_ => false).WithMessage("nope");
}

/// <summary>Never resolved by any test -- used to assert the unregistered-validator path.</summary>
public class UnregisteredRequest;

#region Generic inference fixtures

public class BaseRequest
{
	public string? Value { get; set; }
}

public class DerivedRequest : BaseRequest;

/// <summary>Passes everything, so a failure proves the wrong validator ran -- or none did.</summary>
public class BaseRequestValidator : LSCoreValidatorBase<BaseRequest> { }

public class DerivedRequestValidator : LSCoreValidatorBase<DerivedRequest>
{
	public DerivedRequestValidator() =>
		RuleFor(x => x.Value).NotEmpty().WithMessage("derived validator ran");
}

public interface IShapedRequest
{
	string? Value { get; }
}

public class ShapedRequest : IShapedRequest
{
	public string? Value { get; set; }
}

public class ShapedRequestValidator : LSCoreValidatorBase<IShapedRequest>
{
	public ShapedRequestValidator() =>
		RuleFor(x => x.Value).NotEmpty().WithMessage("interface validator ran");
}

#endregion

#region Threading fixtures

public class ConcurrentRequest
{
	public int Value { get; set; }
}

/// <summary>
/// Fails for odd values only, so a concurrent run can assert per-call results rather than just
/// "nothing blew up".
/// </summary>
public class ConcurrentRequestValidator : LSCoreValidatorBase<ConcurrentRequest>
{
	public ConcurrentRequestValidator() =>
		RuleFor(x => x.Value).Must(x => x % 2 == 0).WithMessage(x => $"{x.Value} is odd");
}

#endregion

#region Scanner fixtures

public class ScannedRequest
{
	public string? Value { get; set; }
}

public class ScannedRequestValidator : LSCoreValidatorBase<ScannedRequest>
{
	public ScannedRequestValidator() => RuleFor(x => x.Value).NotEmpty();
}

/// <summary>Two levels of inheritance, to exercise the scanner's base-type walk.</summary>
public class IndirectlyScannedRequest
{
	public string? Value { get; set; }
}

public abstract class IntermediateValidator : LSCoreValidatorBase<IndirectlyScannedRequest>;

public class IndirectlyScannedRequestValidator : IntermediateValidator
{
	public IndirectlyScannedRequestValidator() => RuleFor(x => x.Value).NotEmpty();
}

#endregion
