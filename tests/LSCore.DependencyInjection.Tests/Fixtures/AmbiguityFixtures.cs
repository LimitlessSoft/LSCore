using LSCore.DependencyInjection.Tests.Fixtures.Foreign;

namespace LSCore.DependencyInjection.Tests.Fixtures
{
	/// <summary>The interface lives in an unrelated namespace; the convention matches on name only.</summary>
	public class CrossNamespace : ICrossNamespace;
}

namespace LSCore.DependencyInjection.Tests.Fixtures.Ambiguity.First
{
	public class AmbiguousService : IAmbiguousService;
}

namespace LSCore.DependencyInjection.Tests.Fixtures.Ambiguity.Second
{
	public class AmbiguousService : IAmbiguousService;
}
