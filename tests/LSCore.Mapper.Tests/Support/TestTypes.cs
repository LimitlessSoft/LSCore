using LSCore.Mapper.Contracts;

namespace LSCore.Mapper.Tests.Support;

public class Person
{
	public string Name { get; init; } = string.Empty;
}

public class PersonDto
{
	public string Name { get; init; } = string.Empty;
}

/// <summary>A second destination for the same source, used to prove lookups are pair-exact.</summary>
public class PersonSummaryDto
{
	public string Name { get; init; } = string.Empty;
}

public class PersonMapper : ILSCoreMapper<Person, PersonDto>
{
	public PersonDto ToMapped(Person source) => new() { Name = source?.Name ?? "<null source>" };
}

/// <summary>
/// Returns null even though <c>ToMapped</c> is declared to return a non-nullable
/// <c>TDestination : class</c>. Nothing in the extension guards against it.
/// </summary>
public class NullReturningMapper : ILSCoreMapper<Person, PersonSummaryDto>
{
	public PersonSummaryDto ToMapped(Person source) => null!;
}

public class MapperFailure(string message) : Exception(message);

public class ThrowingMapper : ILSCoreMapper<Person, ThrowingDestinationDto>
{
	public const string Message = "mapper blew up";

	public ThrowingDestinationDto ToMapped(Person source) => throw new MapperFailure(Message);
}

public class ThrowingDestinationDto;

/// <summary>Records every source it was handed, including nulls, and counts the calls.</summary>
public class RecordingMapper : ILSCoreMapper<Person, PersonDto>
{
	private readonly List<Person?> _sources = [];
	private int _calls;

	public IReadOnlyList<Person?> Sources
	{
		get
		{
			lock (_sources)
				return [.. _sources];
		}
	}

	public int Calls => Volatile.Read(ref _calls);

	public PersonDto ToMapped(Person source)
	{
		lock (_sources)
			_sources.Add(source);
		Interlocked.Increment(ref _calls);
		return new PersonDto { Name = source?.Name ?? "<null source>" };
	}
}

#region Variance

public class Animal
{
	public string Name { get; init; } = string.Empty;
}

public class Dog : Animal;

public class AnimalDto
{
	public string Name { get; init; } = string.Empty;

	public string MappedBy { get; init; } = string.Empty;
}

public class DogDto : AnimalDto;

public class AnimalMapper : ILSCoreMapper<Animal, AnimalDto>
{
	public AnimalDto ToMapped(Animal source) =>
		new() { Name = source.Name, MappedBy = nameof(AnimalMapper) };
}

public class DogMapper : ILSCoreMapper<Dog, DogDto>
{
	public DogDto ToMapped(Dog source) =>
		new() { Name = source.Name, MappedBy = nameof(DogMapper) };
}

public class AnimalToDogDtoMapper : ILSCoreMapper<Animal, DogDto>
{
	public DogDto ToMapped(Animal source) =>
		new() { Name = source.Name, MappedBy = nameof(AnimalToDogDtoMapper) };
}

#endregion

#region Scanner

/// <summary>
/// The source/destination pair the scanner tests use. Kept unique in the assembly so the
/// convention scanner registers exactly one implementation for the closed interface.
/// </summary>
public class ScannedSource
{
	public string Name { get; init; } = string.Empty;
}

public class ScannedDto
{
	public string Name { get; init; } = string.Empty;

	public Guid MapperInstanceId { get; init; }
}

public class ScannedMapper : ILSCoreMapper<ScannedSource, ScannedDto>
{
	private readonly Guid _instanceId = Guid.NewGuid();

	public ScannedDto ToMapped(ScannedSource source) =>
		new() { Name = source.Name, MapperInstanceId = _instanceId };
}

#endregion
