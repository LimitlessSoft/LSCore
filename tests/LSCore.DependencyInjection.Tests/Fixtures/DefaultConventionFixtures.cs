using LSCore.Validation.Domain;

namespace LSCore.DependencyInjection.Tests.Fixtures;

public interface ISimpleService;

public class SimpleService : ISimpleService;

public interface IUnrelatedContract;

/// <summary>Implements an interface whose name is not <c>I</c> + the class name.</summary>
public class Orphan : IUnrelatedContract;

public interface IMultiFace;

public class MultiFace : IMultiFace, IUnrelatedContract;

public interface IAbstractCandidate;

public abstract class AbstractCandidate : IAbstractCandidate;

public interface IGenericCandidate<T>;

/// <summary>
/// The mangled names line up (<c>GenericCandidate`1</c> -> <c>IGenericCandidate`1</c>), so only
/// the <c>IsGenericType</c> guard keeps this open generic out of the container.
/// </summary>
public class GenericCandidate<T> : IGenericCandidate<T>;

public interface IStructCandidate;

public struct StructCandidate : IStructCandidate;

public interface IIEchoContract;

/// <summary>An interface whose own name matches the convention; the <c>IsClass</c> guard skips it.</summary>
public interface IEchoContract : IIEchoContract;

/// <summary>
/// A class whose implemented interface <em>contains</em> the conventional name without being it.
/// The default scanner compares <c>Type.Name</c> for equality, so this is not registered -- unlike
/// the mapper scanner, which uses <c>Contains</c> and has exactly this false-positive.
/// </summary>
public interface ISubstringCandidateExtra;

public class SubstringCandidate : ISubstringCandidateExtra;

public interface INestedCandidate;

public class Outer
{
	public class NestedCandidate : INestedCandidate;
}

public class DoubleBoundRequest;

public interface IDoubleBoundValidator;

/// <summary>Matches the default convention and the validator convention at the same time.</summary>
public class DoubleBoundValidator : LSCoreValidatorBase<DoubleBoundRequest>, IDoubleBoundValidator;

public interface IScopedProbe;

/// <summary>Deliberately named so the default convention does not pick it up.</summary>
public class ScopedProbeImplementation : IScopedProbe;
