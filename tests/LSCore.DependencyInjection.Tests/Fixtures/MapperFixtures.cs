using LSCore.Mapper.Contracts;

namespace LSCore.DependencyInjection.Tests.Fixtures;

public class MapperSource;

public class MapperDestination;

public class UnmappedDestination;

public class SampleMapper : ILSCoreMapper<MapperSource, MapperDestination>
{
	public MapperDestination ToMapped(MapperSource source) => new();
}

public class DualDestinationA;

public class DualDestinationB;

/// <summary>Two mapper interfaces on one class; the scanner takes <c>FirstOrDefault</c> of them.</summary>
public class DualMapper
	: ILSCoreMapper<MapperSource, DualDestinationA>,
		ILSCoreMapper<MapperSource, DualDestinationB>
{
	DualDestinationA ILSCoreMapper<MapperSource, DualDestinationA>.ToMapped(MapperSource source) =>
		new();

	DualDestinationB ILSCoreMapper<MapperSource, DualDestinationB>.ToMapped(MapperSource source) =>
		new();
}

public class AbstractMapperDestination;

public abstract class AbstractMapper : ILSCoreMapper<MapperSource, AbstractMapperDestination>
{
	public abstract AbstractMapperDestination ToMapped(MapperSource source);
}

public class OpenGenericMapperDestination;

public class OpenGenericMapper<T> : ILSCoreMapper<MapperSource, OpenGenericMapperDestination>
	where T : class
{
	public OpenGenericMapperDestination ToMapped(MapperSource source) => new();
}

/// <summary>
/// Nothing to do with LSCore mapping -- but the scanner's test is
/// <c>interface.Name.Contains("ILSCoreMapper")</c>, so this name is enough to match.
/// </summary>
public interface IMyILSCoreMapperHelper;

public class MapperNamingTrap : IMyILSCoreMapperHelper;
