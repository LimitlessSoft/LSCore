using Shouldly;
using Xunit;

namespace LSCore.DependencyInjection.Tests;

/// <summary>
/// Proves the project is wired up: it builds against LSCore.TestKit, xUnit discovers it and
/// Shouldly is available. Delete this once the project has real tests.
/// </summary>
public class ScaffoldingTests
{
	[Fact]
	public void Project_is_wired_up() => true.ShouldBeTrue();
}
