using LSCore.Repository.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LSCore.Repository.Tests;

/// <summary>
/// A parent/child pair with a real restricting foreign key. The TestKit entities are deliberately
/// unrelated, so this model exists purely to let a hard delete run into a provider constraint.
/// </summary>
public class FkParent : LSCoreEntity
{
	public string Name { get; set; } = string.Empty;
	public List<FkChild> Children { get; set; } = [];
}

public class FkChild : LSCoreEntity
{
	public long FkParentId { get; set; }
	public FkParent? Parent { get; set; }
}

public class FkParentMap : LSCoreEntityMap<FkParent>
{
	public override Action<EntityTypeBuilder<FkParent>> Mapper =>
		builder =>
		{
			builder.ToTable("FkParents");
			builder.Property(x => x.Name).IsRequired();
		};
}

public class FkChildMap : LSCoreEntityMap<FkChild>
{
	public override Action<EntityTypeBuilder<FkChild>> Mapper =>
		builder =>
		{
			builder.ToTable("FkChildren");
			builder
				.HasOne(x => x.Parent)
				.WithMany(x => x.Children)
				.HasForeignKey(x => x.FkParentId)
				.OnDelete(DeleteBehavior.Restrict);
		};
}

public class FkDbContext(DbContextOptions<FkDbContext> options)
	: LSCoreDbContext<FkDbContext>(options)
{
	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		modelBuilder.Entity<FkParent>().AddMap(new FkParentMap());
		modelBuilder.Entity<FkChild>().AddMap(new FkChildMap());
	}
}
