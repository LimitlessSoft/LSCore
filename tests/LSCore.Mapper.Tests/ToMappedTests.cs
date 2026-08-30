using LSCore.DependencyInjection;
using LSCore.Mapper.Contracts;
using LSCore.Mapper.Domain;
using LSCore.Mapper.Tests.Support;
using LSCore.TestKit.GlobalState;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Mapper.Tests;

public class ToMappedTests : GlobalStateTestBase
{
	[Fact]
	public void ToMapped_without_a_service_provider_throws_InvalidOperationException()
	{
		Container.ServiceProvider.ShouldBeNull();

		var exception = Should.Throw<InvalidOperationException>(() =>
			new Person { Name = "Ada" }.ToMapped<Person, PersonDto>()
		);

		exception.Message.ShouldContain("UseLSCoreDependencyInjection");
	}

	[Fact]
	public void ToMapped_with_a_registered_mapper_returns_the_mapped_instance()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);

		var result = new Person { Name = "Ada" }.ToMapped<Person, PersonDto>();

		result.ShouldBeOfType<PersonDto>();
		result.Name.ShouldBe("Ada");
	}

	[Fact]
	public void ToMapped_invokes_the_registered_mapper_exactly_once()
	{
		var mapper = Substitute.For<ILSCoreMapper<Person, PersonDto>>();
		var dto = new PersonDto { Name = "Ada" };
		mapper.ToMapped(Arg.Any<Person>()).Returns(dto);
		TestContainer.Install(services => services.AddSingleton(mapper));

		var source = new Person { Name = "Ada" };
		var result = source.ToMapped<Person, PersonDto>();

		result.ShouldBeSameAs(dto);
		mapper.Received(1).ToMapped(source);
	}

	[Fact]
	public void ToMapped_without_a_registered_mapper_throws_InvalidOperationException()
	{
		TestContainer.InstallEmpty();

		var exception = Should.Throw<InvalidOperationException>(() =>
			new Person { Name = "Ada" }.ToMapped<Person, PersonDto>()
		);

		exception.Message.ShouldContain(typeof(Person).FullName!);
		exception.Message.ShouldContain(typeof(PersonDto).FullName!);
		exception.Message.ShouldContain("ILSCoreMapper");
	}

	[Fact]
	public void ToMapped_does_not_find_a_mapper_registered_for_a_different_destination()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);

		Should.Throw<InvalidOperationException>(() =>
			new Person { Name = "Ada" }.ToMapped<Person, PersonSummaryDto>()
		);
	}

	[Fact]
	public void ToMapped_does_not_find_a_mapper_registered_with_the_type_arguments_reversed()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>, PersonMapper>()
		);

		Should.Throw<InvalidOperationException>(() =>
			new PersonDto { Name = "Ada" }.ToMapped<PersonDto, Person>()
		);
	}

	[Fact]
	public void ToMapped_returns_null_when_the_mapper_returns_null()
	{
		// `TDestination : class` plus the non-nullable return type read as a promise of a value,
		// but nothing between the mapper and the caller checks. Pinned so the day a null guard is
		// added it shows up as a deliberate change rather than a silent one.
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonSummaryDto>, NullReturningMapper>()
		);

		var result = new Person { Name = "Ada" }.ToMapped<Person, PersonSummaryDto>();

		result.ShouldBeNull();
	}

	[Fact]
	public void ToMapped_propagates_a_mapper_exception_unwrapped()
	{
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, ThrowingDestinationDto>, ThrowingMapper>()
		);

		var exception = Should.Throw<MapperFailure>(() =>
			new Person { Name = "Ada" }.ToMapped<Person, ThrowingDestinationDto>()
		);

		exception.Message.ShouldBe(ThrowingMapper.Message);
	}

	[Fact]
	public void ToMapped_passes_a_null_source_straight_through_to_the_mapper()
	{
		// There is no null check on the source, and an extension method happily runs on a null
		// receiver, so a null reaches user mapper code that is written against a non-nullable
		// parameter. Every mapper in the wild is one null away from an NRE it never asked for.
		var mapper = new RecordingMapper();
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Person, PersonDto>>(mapper)
		);

		var result = ((Person)null!).ToMapped<Person, PersonDto>();

		mapper.Calls.ShouldBe(1);
		mapper.Sources.ShouldHaveSingleItem().ShouldBeNull();
		result.Name.ShouldBe("<null source>");
	}
}
