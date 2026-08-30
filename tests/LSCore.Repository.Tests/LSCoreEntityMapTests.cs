using LSCore.Repository.Contracts;
using LSCore.TestKit.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NSubstitute;
using Shouldly;
using Xunit;

namespace LSCore.Repository.Tests;

public class LSCoreEntityMapTests
{
	private sealed class UpdatedAtRequiredMap : LSCoreEntityMap<TestEntity>
	{
		public override Action<EntityTypeBuilder<TestEntity>> Mapper =>
			builder =>
			{
				builder.ToTable("TestEntities");
				builder.Property(x => x.UpdatedAt).IsRequired();
			};
	}

	private sealed class RenamingMap : LSCoreEntityMap<TestEntity>
	{
		public override Action<EntityTypeBuilder<TestEntity>> Mapper =>
			builder => builder.ToTable("RenamedTestEntities");
	}

	/// <summary>A context whose model is whatever the test asks for.</summary>
	private sealed class ConfigurableDbContext(
		DbContextOptions<ConfigurableDbContext> options,
		Action<ModelBuilder> configure
	) : LSCoreDbContext<ConfigurableDbContext>(options)
	{
		protected override void OnModelCreating(ModelBuilder modelBuilder) =>
			configure(modelBuilder);
	}

	/// <summary>
	/// EF caches a built model per context type and options, so without this every
	/// <see cref="ConfigurableDbContext"/> in this class would silently reuse the first model
	/// built in the process.
	/// </summary>
	private sealed class NoModelCacheKeyFactory : IModelCacheKeyFactory
	{
		public object Create(DbContext context, bool designTime) => new object();
	}

	private static ConfigurableDbContext CreateContext(Action<ModelBuilder> configure) =>
		new(
			new DbContextOptionsBuilder<ConfigurableDbContext>()
				.UseSqlite("DataSource=:memory:")
				.ReplaceService<IModelCacheKeyFactory, NoModelCacheKeyFactory>()
				.Options,
			configure
		);

	private static EntityTypeBuilder<TestEntity> Build(ILSCoreEntityMap<TestEntity> map)
	{
		var builder = new ModelBuilder().Entity<TestEntity>();
		map.Map(builder);
		return builder;
	}

	private static ConfigurationSource? NullabilitySource(
		EntityTypeBuilder<TestEntity> builder,
		string propertyName
	) =>
		(
			(IConventionProperty)builder.Metadata.FindProperty(propertyName)!
		).GetIsNullableConfigurationSource();

	[Fact]
	public void Default_mapping_makes_Id_the_primary_key()
	{
		var builder = Build(new TestEntityMap());

		builder.Metadata.FindPrimaryKey()!.Properties.Select(x => x.Name).ShouldBe(["Id"]);
	}

	[Fact]
	public void Default_mapping_configures_CreatedAt_and_IsActive_as_required()
	{
		var builder = Build(new TestEntityMap());

		NullabilitySource(builder, nameof(TestEntity.CreatedAt))
			.ShouldBe(ConfigurationSource.Explicit);
		NullabilitySource(builder, nameof(TestEntity.IsActive))
			.ShouldBe(ConfigurationSource.Explicit);
		builder.Metadata.FindProperty(nameof(TestEntity.CreatedAt))!.IsNullable.ShouldBeFalse();
		builder.Metadata.FindProperty(nameof(TestEntity.IsActive))!.IsNullable.ShouldBeFalse();
	}

	[Fact]
	public void Default_mapping_configures_CreatedBy_the_same_way_as_CreatedAt()
	{
		var builder = Build(new TestEntityMap());

		// CreatedBy is mapped explicitly alongside CreatedAt; it is not left to convention.
		NullabilitySource(builder, nameof(TestEntity.CreatedBy))
			.ShouldBe(ConfigurationSource.Explicit);
		builder.Metadata.FindProperty(nameof(TestEntity.CreatedBy))!.IsNullable.ShouldBeFalse();
	}

	[Fact]
	public void Default_mapping_configures_the_update_audit_fields_as_optional()
	{
		var builder = Build(new TestEntityMap());

		builder.Metadata.FindProperty(nameof(TestEntity.UpdatedAt))!.IsNullable.ShouldBeTrue();
		builder.Metadata.FindProperty(nameof(TestEntity.UpdatedBy))!.IsNullable.ShouldBeTrue();
		NullabilitySource(builder, nameof(TestEntity.UpdatedAt))
			.ShouldBe(ConfigurationSource.Explicit);
		NullabilitySource(builder, nameof(TestEntity.UpdatedBy))
			.ShouldBe(ConfigurationSource.Explicit);
	}

	[Fact]
	public void Map_applies_Mapper_after_the_default_fields()
	{
		var builder = Build(new UpdatedAtRequiredMap());

		// Defaults run first, so a Mapper that re-declares one of them wins.
		builder.Metadata.FindProperty(nameof(TestEntity.UpdatedAt))!.IsNullable.ShouldBeFalse();
	}

	[Fact]
	public void Map_applies_Mapper_configuration_of_its_own()
	{
		var builder = Build(new TestEntityMap());

		builder.Metadata.GetTableName().ShouldBe("TestEntities");
		builder.Metadata.FindProperty(nameof(TestEntity.Name))!.IsNullable.ShouldBeFalse();
		builder.Metadata.FindProperty(nameof(TestEntity.Rank))!.IsNullable.ShouldBeTrue();
	}

	[Fact]
	public void Map_returns_the_builder_it_was_given()
	{
		var builder = new ModelBuilder().Entity<TestEntity>();

		new TestEntityMap().Map(builder).ShouldBeSameAs(builder);
	}

	[Fact]
	public void SuppressDefaultMapping_declares_neither_the_audit_fields_nor_the_key()
	{
		var builder = Build(new TestEntityMap(suppressDefaultMapping: true));

		builder.Metadata.FindProperty(nameof(TestEntity.CreatedAt)).ShouldBeNull();
		builder.Metadata.FindProperty(nameof(TestEntity.CreatedBy)).ShouldBeNull();
		builder.Metadata.FindProperty(nameof(TestEntity.UpdatedAt)).ShouldBeNull();
		builder.Metadata.FindPrimaryKey().ShouldBeNull();

		// Only what the Mapper itself declares survives.
		builder.Metadata.FindProperty(nameof(TestEntity.Name))!.IsNullable.ShouldBeFalse();
	}

	[Fact]
	public void SuppressDefaultMapping_still_produces_a_keyed_model_because_convention_finds_Id()
	{
		using var context = CreateContext(modelBuilder =>
			modelBuilder
				.Entity<TestEntity>()
				.AddMap(new TestEntityMap(suppressDefaultMapping: true))
		);

		var entityType = context.Model.FindEntityType(typeof(TestEntity));

		// Dropping the explicit HasKey does not leave the entity keyless: once the model is
		// finalised, EF's key-discovery convention picks up the `Id` that ILSCoreEntity forces
		// every entity to have, so there is no "no key configured" model error to observe.
		entityType.ShouldNotBeNull();
		entityType.FindPrimaryKey()!.Properties.Select(x => x.Name).ShouldBe(["Id"]);
		entityType.FindProperty(nameof(TestEntity.CreatedAt)).ShouldNotBeNull();
	}

	[Fact]
	public void Two_maps_on_the_same_entity_type_apply_in_order_with_the_last_one_winning()
	{
		using var context = CreateContext(modelBuilder =>
		{
			modelBuilder.Entity<TestEntity>().AddMap(new TestEntityMap());
			modelBuilder.Entity<TestEntity>().AddMap(new RenamingMap());
		});

		context
			.Model.FindEntityType(typeof(TestEntity))!
			.GetTableName()
			.ShouldBe("RenamedTestEntities");
	}

	[Fact]
	public void AddMap_delegates_to_the_maps_own_Map_and_returns_its_result()
	{
		var builder = new ModelBuilder().Entity<TestEntity>();
		var map = Substitute.For<ILSCoreEntityMap<TestEntity>>();
		map.Map(builder).Returns(builder);

		var result = builder.AddMap(map);

		map.Received(1).Map(builder);
		result.ShouldBeSameAs(builder);
	}

	[Fact]
	public void A_map_is_applied_to_the_real_model_through_the_test_context()
	{
		using var fixture = new SqliteTestDbContextFixture();
		using var context = fixture.CreateContext();

		var entityType = context.Model.FindEntityType(typeof(TestEntity))!;

		entityType.GetTableName().ShouldBe("TestEntities");
		entityType.FindPrimaryKey()!.Properties.Select(x => x.Name).ShouldBe(["Id"]);
		entityType.FindProperty(nameof(TestEntity.Name))!.IsNullable.ShouldBeFalse();
	}
}
