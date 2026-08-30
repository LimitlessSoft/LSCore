using LSCore.Repository;
using LSCore.Repository.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LSCore.TestKit.Data;

/// <summary>
/// A minimal <see cref="LSCoreEntity"/> for repository and paging tests: one required string and
/// one nullable value type, which is enough to exercise sorting, filtering and null ordering.
/// </summary>
public class TestEntity : LSCoreEntity
{
	public string Name { get; set; } = string.Empty;
	public int? Rank { get; set; }
}

public class TestEntityMap : LSCoreEntityMap<TestEntity>
{
	public TestEntityMap() { }

	public TestEntityMap(bool suppressDefaultMapping)
		: base(suppressDefaultMapping) { }

	public override Action<EntityTypeBuilder<TestEntity>> Mapper =>
		builder =>
		{
			builder.ToTable("TestEntities");
			builder.Property(x => x.Name).IsRequired();
			builder.Property(x => x.Rank).IsRequired(false);
		};
}

/// <summary>
/// A second entity, for tests that need two tables -- foreign keys, cascade behaviour, or a
/// repository over a type the first repository does not know about.
/// </summary>
public class RelatedTestEntity : LSCoreEntity
{
	public long TestEntityId { get; set; }
	public string Note { get; set; } = string.Empty;
}

public class RelatedTestEntityMap : LSCoreEntityMap<RelatedTestEntity>
{
	public override Action<EntityTypeBuilder<RelatedTestEntity>> Mapper =>
		builder =>
		{
			builder.ToTable("RelatedTestEntities");
			builder.Property(x => x.Note).IsRequired();
		};
}
