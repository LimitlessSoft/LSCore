using LSCore.Mapper.Contracts;
using LSCore.Mapper.Domain;
using LSCore.Mapper.Tests.Support;
using LSCore.TestKit.GlobalState;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace LSCore.Mapper.Tests;

/// <summary>
/// <c>ILSCoreMapper&lt;in TSource, out TDestination&gt;</c> is declared variant, but the lookup is
/// <c>GetService(typeof(ILSCoreMapper&lt;TSource, TDestination&gt;))</c> against a closed generic
/// key. DI resolution is by exact type, so none of the assignments the variance annotations permit
/// are reachable through <c>ToMapped</c>. These tests pin that gap: the interface advertises
/// flexibility the container does not provide.
/// </summary>
public class VarianceTests : GlobalStateTestBase
{
	[Fact]
	public void ToMapped_does_not_find_a_base_source_mapper_for_a_derived_source()
	{
		var mapper = new AnimalMapper();
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Animal, AnimalDto>>(mapper)
		);

		// Contravariance makes this assignment legal, so the registered instance *is* a usable
		// ILSCoreMapper<Dog, AnimalDto> as far as the type system is concerned.
		ILSCoreMapper<Dog, AnimalDto> usableByVariance = mapper;
		usableByVariance.ToMapped(new Dog { Name = "Rex" }).MappedBy.ShouldBe(nameof(AnimalMapper));

		// The container disagrees: nothing is registered under the exact closed type.
		Should.Throw<InvalidOperationException>(() =>
			new Dog { Name = "Rex" }.ToMapped<Dog, AnimalDto>()
		);
	}

	[Fact]
	public void ToMapped_does_not_find_a_derived_destination_mapper_for_a_base_destination()
	{
		var mapper = new AnimalToDogDtoMapper();
		TestContainer.Install(services =>
			services.AddSingleton<ILSCoreMapper<Animal, DogDto>>(mapper)
		);

		// Covariance makes this assignment legal.
		ILSCoreMapper<Animal, AnimalDto> usableByVariance = mapper;
		usableByVariance
			.ToMapped(new Animal { Name = "Rex" })
			.MappedBy.ShouldBe(nameof(AnimalToDogDtoMapper));

		Should.Throw<InvalidOperationException>(() =>
			new Animal { Name = "Rex" }.ToMapped<Animal, AnimalDto>()
		);
	}

	[Fact]
	public void ToMapped_resolves_the_mapper_for_the_explicit_type_arguments()
	{
		TestContainer.Install(services =>
		{
			services.AddSingleton<ILSCoreMapper<Animal, AnimalDto>, AnimalMapper>();
			services.AddSingleton<ILSCoreMapper<Dog, DogDto>, DogMapper>();
		});

		new Dog { Name = "Rex" }
			.ToMapped<Dog, DogDto>()
			.MappedBy.ShouldBe(nameof(DogMapper));
		new Animal { Name = "Rex" }
			.ToMapped<Animal, AnimalDto>()
			.MappedBy.ShouldBe(nameof(AnimalMapper));
	}

	[Fact]
	public void ToMapped_dispatches_on_the_explicit_type_arguments_not_the_runtime_type()
	{
		TestContainer.Install(services =>
		{
			services.AddSingleton<ILSCoreMapper<Animal, AnimalDto>, AnimalMapper>();
			services.AddSingleton<ILSCoreMapper<Dog, DogDto>, DogMapper>();
		});

		Animal dogAsAnimal = new Dog { Name = "Rex" };

		// TSource comes from the call site, never from source.GetType(), so a Dog held in an
		// Animal-typed variable is mapped by the Animal mapper.
		dogAsAnimal.ToMapped<Animal, AnimalDto>().MappedBy.ShouldBe(nameof(AnimalMapper));
	}
}
