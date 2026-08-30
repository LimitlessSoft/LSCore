using LSCore.Common.Contracts;
using Shouldly;
using Xunit;

namespace LSCore.Common.Tests;

public class LSCoreIdRequestTests
{
	[Fact]
	public void Parameterless_constructor_leaves_Id_at_zero() =>
		new LSCoreIdRequest().Id.ShouldBe(0);

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(-1)]
	[InlineData(long.MinValue)]
	[InlineData(long.MaxValue)]
	public void Constructor_assigns_Id(long id) => new LSCoreIdRequest(id).Id.ShouldBe(id);

	[Fact]
	public void Id_is_settable_after_construction()
	{
		var request = new LSCoreIdRequest(1);

		request.Id = 2;

		request.Id.ShouldBe(2);
	}

	[Fact]
	public void Id_is_settable_through_an_object_initializer() =>
		new LSCoreIdRequest { Id = 7 }.Id.ShouldBe(7);
}
