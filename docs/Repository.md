# LSCore Repository -- Internal Documentation

This document covers the internal architecture, design decisions, and extension points of the LSCore Repository module. It is intended for contributors and developers working on the framework itself.

## Project Structure

```
src/LSCore.Repository/
  LSCore.Repository.Contracts/          # Interfaces and base entity class (NuGet: LSCore.Repository.Contracts)
    ILSCoreEntityBase.cs                # Minimal entity interface (Id only)
    ILSCoreEntity.cs                    # Full entity interface with audit fields
    LSCoreEntity.cs                     # Concrete base entity class
    ILSCoreRepositoryBase.cs            # Repository CRUD interface
    ILSCoreEntityMap.cs                 # Entity mapping interface
    ILSCoreDbContext.cs                 # Minimal DbContext interface
    ILSCoreCurrentUserProvider.cs       # Current-user seam for CreatedBy/UpdatedBy
    LSCore.Repository.Contracts.csproj

  LSCore.Repository/                    # Implementations (NuGet: LSCore.Repository)
    LSCoreRepositoryBase.cs             # Repository implementation
    LSCoreEntityMap.cs                  # Entity mapping base class
    LSCoreDbContext.cs                  # DbContext base class
    LSCoreExtensions.cs                 # AddMap extension method
    LSCore.Repository.csproj
```

Tests live in `tests/LSCore.Repository.Tests` (SQLite and in-memory EF Core contexts from `tests/LSCore.TestKit`). They pin most of the edge cases described below, including the warts.

## Dependency Graph

```
LSCore.Repository
  -> LSCore.Repository.Contracts
  -> LSCore.Exceptions
       (provides LSCoreNotFoundException)

LSCore.Repository.Contracts
  -> Microsoft.EntityFrameworkCore 10.0.x
  -> Microsoft.Extensions.Configuration.Abstractions 10.0.x
```

The Contracts package takes a dependency on `Microsoft.EntityFrameworkCore` because `ILSCoreEntityMap` references `EntityTypeBuilder<TEntity>` from EF Core's `Microsoft.EntityFrameworkCore.Metadata.Builders` namespace. The `ILSCoreDbContext` interface also references `DbSet<T>`. Nothing in the package uses `Microsoft.Extensions.Configuration.Abstractions`; the reference is carried as-is and pinned by `tests/LSCore.Architecture.Tests/DependencyContractTests.cs`, so removing it is a deliberate dependency change.

## Contracts vs. Implementations

The split into two packages serves a clear purpose:

- **LSCore.Repository.Contracts** -- contains everything a consumer needs to *define* entities, repository interfaces, and entity map interfaces. A domain/service layer project can reference this package alone so it can work with `ILSCoreRepositoryBase<T>` and `LSCoreEntity` without pulling in the full EF Core implementation.
- **LSCore.Repository** -- contains the concrete implementations that require EF Core. This is referenced only by the actual data access project (the one that registers the DbContext and repositories in DI).

This separation allows the classic "depend on abstractions, not on concretions" approach. Service layers can depend on `ILSCoreRepositoryBase<Product>` without knowing anything about EF Core.

---

## LSCoreRepositoryBase Internals

Source: `/src/LSCore.Repository/LSCore.Repository/LSCoreRepositoryBase.cs`

### Constructor

```csharp
public class LSCoreRepositoryBase<TEntity>(
    ILSCoreDbContext dbContext,
    ILSCoreCurrentUserProvider? currentUserProvider = null,
    TimeProvider? timeProvider = null
) : ILSCoreRepositoryBase<TEntity>
    where TEntity : LSCoreEntity
```

Uses C# 12 primary constructor syntax. The parameters are captured and used throughout the class without being stored as separate fields. The generic constraint `where TEntity : LSCoreEntity` (not the interface `ILSCoreEntity`) ensures the repository works with the concrete base class.

Both extra parameters are optional, so an existing `MyRepository(ILSCoreDbContext dbContext) : LSCoreRepositoryBase<MyEntity>(dbContext)` keeps compiling and behaving as before.

Two protected members read them, and either can be overridden instead of injected:

```csharp
protected virtual DateTime UtcNow =>
    (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;

protected virtual long? CurrentUserId => currentUserProvider?.CurrentUserId;
```

### The current user seam

`ILSCoreCurrentUserProvider` (in `LSCore.Repository.Contracts`) is what lets the repository maintain `CreatedBy` and `UpdatedBy`:

```csharp
public interface ILSCoreCurrentUserProvider
{
    long? CurrentUserId { get; }
}
```

The repository layer has no notion of authentication, and `LSCore.Repository` deliberately does not reference `LSCore.Auth` -- the two modules compose in the consuming application instead. With LSCore.Auth, the implementation is a few lines over the scoped `LSCoreAuthContextEntity<long>`:

```csharp
public class CurrentUserProvider(LSCoreAuthContextEntity<long> authContext)
    : ILSCoreCurrentUserProvider
{
    public long? CurrentUserId => authContext.IsAuthenticated ? authContext.Identifier : null;
}
```

`LSCoreAuthContextEntity<TEntityIdentifier>` is registered scoped by `AddLSCoreAuthUserPass` (and populated by the auth middleware), so this only works when that is in place. Register the provider (`services.AddScoped<ILSCoreCurrentUserProvider, CurrentUserProvider>()`) and take it in the derived repository's constructor:

```csharp
public class UserRepository(ILSCoreDbContext dbContext, ILSCoreCurrentUserProvider currentUser)
    : LSCoreRepositoryBase<UserEntity>(dbContext, currentUser), IUserRepository;
```

When no provider is supplied, or when it returns `null` (an unauthenticated request, a background job), the `*By` fields are left untouched and the caller owns them, exactly as before this seam existed.

### The clock seam

`timeProvider` defaults to `TimeProvider.System`, so `UtcNow` is real time in production. Passing a fake `TimeProvider` makes `CreatedAt`/`UpdatedAt` exactly assertable in tests instead of range-checked.

### Read Operations

```csharp
public virtual TEntity Get(long id) => GetOrDefault(id) ?? throw new LSCoreNotFoundException();

public virtual TEntity? GetOrDefault(long id) =>
    dbContext.Set<TEntity>().FirstOrDefault(x => x.IsActive && x.Id == id);

public virtual IQueryable<TEntity> GetMultiple() =>
    dbContext.Set<TEntity>().Where(x => x.IsActive);
```

Key behaviors:

- **All reads filter on `IsActive`**. There is no built-in way to query soft-deleted records through the base repository. If a consumer needs access to inactive records, they must override these methods or query the `DbSet` directly.
- `Get` delegates to `GetOrDefault` and throws `LSCoreNotFoundException` (from `LSCore.Exceptions`) on null. This means the not-found check is centralized in `GetOrDefault`.
- `GetMultiple` returns `IQueryable`, not `IEnumerable`. This allows consumers to compose additional LINQ filters before execution, keeping queries efficient.

### Insert Operations

```csharp
public virtual void Insert(TEntity entity) => Insert([entity]);

public virtual void Insert(IEnumerable<TEntity> entities)
{
    var lsCoreEntities = entities.ToList();
    var now = UtcNow;
    var currentUserId = CurrentUserId;

    foreach (var entity in lsCoreEntities)
    {
        entity.CreatedAt = now;
        entity.IsActive = true;

        if (currentUserId.HasValue && entity.CreatedBy == default)
            entity.CreatedBy = currentUserId.Value;
    }

    dbContext.Set<TEntity>().AddRange(lsCoreEntities);
    dbContext.SaveChanges();
}
```

- The single-entity overload delegates to the batch overload using a collection expression (`[entity]`).
- `CreatedAt` is always overwritten to `UtcNow` regardless of any value the caller may have set.
- `IsActive` is always forced to `true` on insert.
- `CreatedBy` is stamped from `CurrentUserId` **only if the caller left it at `0`**. A value the caller assigned wins, because inserting on behalf of someone other than the current user (imports, admin-created records) is legitimate, and callers had to set the field themselves before the provider existed.
- All entities in one call share a single timestamp, taken once before the loop.
- `SaveChanges()` is called immediately. There is no unit-of-work batching across multiple repository calls.

### Update Operations

```csharp
public virtual void Update(TEntity entity) => Update([entity]);

public virtual void Update(IEnumerable<TEntity> entities)
{
    var lsCoreEntities = entities.ToList();
    var now = UtcNow;
    var currentUserId = CurrentUserId;

    foreach (var entity in lsCoreEntities)
    {
        entity.UpdatedAt = now;

        if (currentUserId.HasValue)
            entity.UpdatedBy = currentUserId.Value;
    }

    dbContext.Set<TEntity>().UpdateRange(lsCoreEntities);
    dbContext.SaveChanges();
}
```

- Same delegation pattern: single routes to batch.
- `UpdatedAt` and, when a current user is available, `UpdatedBy` are set automatically. Unlike `CreatedBy`, `UpdatedBy` is always overwritten: whatever it held describes the *previous* write, so there is no caller-assigned value to preserve.
- Uses EF Core's `UpdateRange`, which attaches detached entities and marks **every** property modified. A detached entity built from a partial DTO therefore writes defaults over the columns it did not populate -- including `CreatedAt`, `CreatedBy` and `IsActive`. Load the entity first (or set those fields) before calling `Update`.
- `Update` does not filter on `IsActive`, so a soft-deleted entity can be updated (and stays inactive unless the caller flips `IsActive`).
- An entity whose `Id` has no row fails in `SaveChanges()` with EF Core's `DbUpdateConcurrencyException`, not `LSCoreNotFoundException`.
- `SaveChanges()` runs even for an empty collection.

### UpdateOrInsert

```csharp
public virtual void UpdateOrInsert(TEntity entity)
{
    if (entity.Id == 0)
        Insert(entity);
    else
        Update(entity);
}
```

Uses `Id == 0` as the heuristic for "this is a new entity." This works because `long` defaults to `0` and database-generated IDs will always be non-zero after insert. Any other id -- including a negative one -- takes the update path, so an id with no row throws `DbUpdateConcurrencyException` (see above). The insert path never revives a previously soft-deleted row; it always adds a new one.

### Soft Delete

```csharp
public virtual void SoftDelete(long id) => SoftDelete([id]);
public virtual void SoftDelete(TEntity entity) => SoftDelete([entity]);
public virtual void SoftDelete(IEnumerable<long> ids) => SoftDelete(GetForDelete(ids));

public virtual void SoftDelete(IEnumerable<TEntity> entities)
{
    var lsCoreEntities = entities.Where(x => x.IsActive).ToList();

    if (lsCoreEntities.Count == 0)
        return;

    var now = UtcNow;
    var currentUserId = CurrentUserId;

    foreach (var entity in lsCoreEntities)
    {
        entity.UpdatedAt = now;
        entity.IsActive = false;

        if (currentUserId.HasValue)
            entity.UpdatedBy = currentUserId.Value;
    }

    dbContext.SaveChanges();
}
```

- Soft delete sets `IsActive = false` and updates `UpdatedAt`, and `UpdatedBy` when a current user is available.
- **Idempotent**: entities that are already inactive are skipped, so their `UpdatedAt`/`UpdatedBy` are not bumped. If nothing in the batch is active, the method returns without calling `SaveChanges()`.
- Unlike `Update`, the entity overloads never call `Update`/`Attach` -- they mutate the objects and rely on the change tracker. An entity passed in that the context is not tracking (for example one loaded by a different context, or built by hand) is flipped in memory but **nothing is persisted**. The id overloads are safe because `GetForDelete` loads tracked entities. (Follows from the code; no test pins it.)
- All id-based overloads (single and batch) route through the private `GetForDelete` helper rather than `Get`:

```csharp
private List<TEntity> GetForDelete(IEnumerable<long> ids)
{
    var requestedIds = ids.Distinct().ToList();

    if (requestedIds.Count == 0)
        return [];

    var entities = dbContext.Set<TEntity>().Where(x => requestedIds.Contains(x.Id)).ToList();

    if (entities.Count != requestedIds.Count)
        throw new LSCoreNotFoundException();

    return entities;
}
```

- `GetForDelete` deliberately **ignores `IsActive`**, so soft-deleting an already soft-deleted id is a no-op rather than an error.
- It throws `LSCoreNotFoundException` if **any** requested id has no row (active or not). Duplicate ids are collapsed first; an empty id list is a no-op.

### Hard Delete

```csharp
public virtual void HardDelete(long id) => HardDelete([id]);
public virtual void HardDelete(TEntity entity) => HardDelete([entity]);
public virtual void HardDelete(IEnumerable<long> ids) => HardDelete(GetForDelete(ids));

public virtual void HardDelete(IEnumerable<TEntity> entities)
{
    dbContext.Set<TEntity>().RemoveRange(entities);
    dbContext.SaveChanges();
}
```

- Permanently removes records. No soft-delete flag, no undo.
- Id resolution goes through the same `GetForDelete` helper, so a soft-deleted row **can** be purged by id, and any missing id throws `LSCoreNotFoundException`.
- The entity overloads remove whatever they are given, active or not.
- Unlike `SoftDelete`, there is no short-circuit: an empty id list or empty collection still calls `SaveChanges()` (flushing anything else pending on the context).
- Dependent rows are not handled: when the database restricts the delete through a foreign key, the provider's error surfaces as EF Core's `DbUpdateException`.

---

## LSCoreEntityMap Internals

Source: `/src/LSCore.Repository/LSCore.Repository/LSCoreEntityMap.cs`

```csharp
public abstract class LSCoreEntityMap<TEntity> : ILSCoreEntityMap<TEntity>
    where TEntity : class, ILSCoreEntity
{
    private bool SuppressDefaultMapping { get; set; } = false;
    public abstract Action<EntityTypeBuilder<TEntity>> Mapper { get; }

    protected LSCoreEntityMap() { }

    protected LSCoreEntityMap(bool suppressDefaultMapping)
    {
        SuppressDefaultMapping = suppressDefaultMapping;
    }

    public EntityTypeBuilder<TEntity> Map(EntityTypeBuilder<TEntity> entityTypeBuilder)
    {
        if (SuppressDefaultMapping == false)
            MapDefaultFields(entityTypeBuilder);

        Mapper(entityTypeBuilder);

        return entityTypeBuilder;
    }

    private void MapDefaultFields(EntityTypeBuilder<TEntity> entityTypeBuilder)
    {
        entityTypeBuilder.HasKey(x => x.Id);
        entityTypeBuilder.Property(x => x.CreatedAt).IsRequired();
        entityTypeBuilder.Property(x => x.CreatedBy).IsRequired();
        entityTypeBuilder.Property(x => x.IsActive).IsRequired();
        entityTypeBuilder.Property(x => x.UpdatedAt).IsRequired(false);
        entityTypeBuilder.Property(x => x.UpdatedBy).IsRequired(false);
    }
}
```

### How Mapping Works

1. The `Map` method is called (either directly, `modelBuilder.Entity<Product>(b => new ProductMap().Map(b))`, or via the `AddMap` extension). `Map` is not virtual; customisation goes through `Mapper`.
2. If `SuppressDefaultMapping` is `false` (the default), `MapDefaultFields` runs first, configuring the standard `LSCoreEntity` fields.
3. Then the abstract `Mapper` action runs, applying entity-specific configuration.
4. The `EntityTypeBuilder` is returned, allowing further chaining if needed.

### Default Field Mappings

| Field | Configuration |
|-------|--------------|
| `Id` | `HasKey(x => x.Id)` -- primary key |
| `CreatedAt` | `IsRequired()` |
| `CreatedBy` | `IsRequired()` |
| `IsActive` | `IsRequired()` |
| `UpdatedAt` | `IsRequired(false)` -- nullable |
| `UpdatedBy` | `IsRequired(false)` -- nullable |

`CreatedBy` is mapped explicitly rather than left to EF Core's convention for a non-nullable `long`, so the default mapping states the same thing for both `*By` fields. If you need a different configuration for it, configure it in your `Mapper` override.

### Suppressing Default Mapping

Passing `true` to the `suppressDefaultMapping` constructor parameter skips `MapDefaultFields` entirely. This gives full control when the standard mapping does not fit (for example, a composite key, or a different primary key type). When suppressed, the consumer is responsible for mapping all fields, including `Id`, `CreatedAt`, `CreatedBy`, `IsActive`, `UpdatedAt`, and `UpdatedBy`.

### Generic Constraint Difference

The `LSCoreEntityMap<TEntity>` constraint is `where TEntity : class, ILSCoreEntity`, while `LSCoreRepositoryBase<TEntity>` constrains to `where TEntity : LSCoreEntity` (the concrete class). This means entity maps technically accept any class implementing `ILSCoreEntity`, but repositories require the `LSCoreEntity` base class. In practice, entities should always extend `LSCoreEntity` to work with both.

---

## LSCoreDbContext Internals

Source: `/src/LSCore.Repository/LSCore.Repository/LSCoreDbContext.cs`

```csharp
public abstract class LSCoreDbContext<TContext>(DbContextOptions<TContext> options)
    : DbContext(options), ILSCoreDbContext
    where TContext : DbContext;
```

This is intentionally minimal. It:

1. Extends `DbContext` (EF Core's base class), passing through `DbContextOptions<TContext>`.
2. Implements `ILSCoreDbContext`, which is satisfied by `DbContext`'s existing `Set<T>()` and `SaveChanges()` methods.
3. Uses the self-referencing generic pattern (`TContext : DbContext`) so that `DbContextOptions<TContext>` correctly resolves to the concrete context type at registration time.

### Entity Map Discovery

LSCoreDbContext does **not** automatically discover or apply entity maps. The consuming DbContext must override `OnModelCreating` and apply maps explicitly:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    base.OnModelCreating(modelBuilder);

    // Option A: Call Map from a lambda (a method group does not compile:
    // Map returns EntityTypeBuilder<T>, Entity<T>() wants an Action -- CS0407)
    modelBuilder.Entity<Product>(b => new ProductMap().Map(b));

    // Option B: Use the AddMap extension
    modelBuilder.Entity<Product>().AddMap(new ProductMap());
}
```

This is a deliberate design choice -- explicit configuration over magic. There is no assembly scanning, no marker interfaces for auto-discovery, and no `IEntityTypeConfiguration<T>` integration. Each entity map must be manually wired in `OnModelCreating`.

---

## Extension Methods

Source: `/src/LSCore.Repository/LSCore.Repository/LSCoreExtensions.cs`

```csharp
public static class LSCoreExtensions
{
    public static EntityTypeBuilder<TEntity> AddMap<TEntity>(
        this EntityTypeBuilder<TEntity> entityTypeBuilder,
        ILSCoreEntityMap<TEntity> map
    )
        where TEntity : class => map.Map(entityTypeBuilder);
}
```

`AddMap` is syntactic sugar. It calls `map.Map(entityTypeBuilder)` and returns the builder. The two approaches to applying a map are functionally identical:

```csharp
// These are equivalent:
modelBuilder.Entity<Product>(b => new ProductMap().Map(b));
modelBuilder.Entity<Product>().AddMap(new ProductMap());
```

The `AddMap` variant is what the tests and TestKit use, and it chains. Note its constraint is only `TEntity : class`, because it accepts any `ILSCoreEntityMap<TEntity>`, not just `LSCoreEntityMap<TEntity>`.

---

## Design Decisions

### Why ILSCoreDbContext instead of depending on DbContext directly

`LSCoreRepositoryBase` depends on `ILSCoreDbContext`, not on `DbContext` or `LSCoreDbContext`. This:

- Keeps the repository testable. You can substitute `ILSCoreDbContext` (the tests use NSubstitute) and assert on `SaveChanges()` calls without the real context persisting anything.
- Enforces a minimal surface area -- the repository only needs `Set<T>()` and `SaveChanges()`.

The abstraction is not EF-free: `Set<T>()` returns EF Core's `DbSet<T>`, so even a substitute has to hand back a `DbSet<T>` from some real (for example in-memory) `DbContext`, which is what `LSCoreDbContextTests` does.

### Why SaveChanges in every operation

Each `Insert`, `Update`, `SoftDelete`, and `HardDelete` calls `SaveChanges()` immediately (the only exception is a `SoftDelete` whose entities are all already inactive, which returns without touching the context). This trades off unit-of-work batching for simplicity:

- Every operation is self-contained and atomic at the repository level.
- Consumers do not need to remember to call `SaveChanges()`.
- The tradeoff is that cross-repository transactions require explicit `DbContext` transaction management outside the repository pattern. The repository never opens a transaction itself, so a caller-supplied `Database.BeginTransaction()` can wrap several calls; without one, an earlier write stays committed when a later call fails.
- `SaveChanges()` saves the whole context, not just this repository's entities: any repository (or caller code) sharing the scoped context has its pending changes flushed by whichever call saves next.

Reads (`Get`, `GetOrDefault`, `GetMultiple`) never save.

### Why LSCoreEntity is a class, not just an interface

The repository generic constraint is `where TEntity : LSCoreEntity` (class), not `where TEntity : ILSCoreEntity` (interface). This ensures:

- All entities share the exact same property implementations (no risk of mismatched property behavior).
- The `new` keyword on `ILSCoreEntity.Id` (which shadows `ILSCoreEntityBase.Id`) is resolved cleanly through the concrete class: `LSCoreEntity.Id` implements both.

### Why entity maps are not auto-discovered

Requiring explicit `OnModelCreating` wiring instead of assembly-scanning:

- Makes the configuration explicit and auditable. You can read `OnModelCreating` and know exactly what is mapped.
- Avoids hidden performance costs from reflection-based scanning on startup.
- Avoids surprises when maps from referenced assemblies are unexpectedly picked up.

### Why two entity interfaces (ILSCoreEntityBase and ILSCoreEntity)

`ILSCoreEntityBase` provides the absolute minimum contract (just `Id`). `ILSCoreEntity` extends it with audit and soft-delete fields. The intent is to let code work with any entity that has an `Id` without requiring audit fields. In practice nothing in `src/` consumes `ILSCoreEntityBase` today -- `LSCoreRepositoryBase` requires `LSCoreEntity` and `LSCoreEntityMap` requires `ILSCoreEntity` -- so it is an extension point for consumers rather than something the framework relies on.

---

## Extending the Repository Layer

### Adding a new base repository method

To add a method available to all repositories, you have two options:

**Option A: Extend `ILSCoreRepositoryBase` and `LSCoreRepositoryBase`** -- requires modifying the framework itself. Add the method signature to the interface and the implementation to the base class.

**Option B: Create an intermediate base class** -- does not require framework changes:

```csharp
public abstract class AppRepositoryBase<TEntity>(
    ILSCoreDbContext dbContext,
    ILSCoreCurrentUserProvider? currentUser = null
) : LSCoreRepositoryBase<TEntity>(dbContext, currentUser)
    where TEntity : LSCoreEntity
{
    public virtual int Count()
    {
        return GetMultiple().Count();
    }

    public virtual bool Exists(long id)
    {
        return GetOrDefault(id) != null;
    }
}
```

Then derive your repositories from `AppRepositoryBase<T>` instead of `LSCoreRepositoryBase<T>`. Forward the optional constructor parameters, or the audit `*By` stamping is silently lost.

Every public member of `LSCoreRepositoryBase` is `virtual`, and so are the `UtcNow` and `CurrentUserId` seams, so behaviour can also be changed per repository by overriding. `GetForDelete` is private, though: changing how deletes resolve ids means overriding the id-based `SoftDelete`/`HardDelete` overloads.

### Adding async support

The current repository base is synchronous. To add async operations:

1. Define a new interface (e.g., `ILSCoreAsyncRepositoryBase<TEntity>`) with async method signatures.
2. Create a new base class that wraps the same `ILSCoreDbContext` but uses `await dbContext.Set<T>().FirstOrDefaultAsync(...)`, etc.
3. You will need to extend `ILSCoreDbContext` with `Task<int> SaveChangesAsync(CancellationToken)` or depend on `DbContext` directly.

### Customizing the entity base

If you need additional standard fields (e.g., `TenantId` for multi-tenancy), create an intermediate entity class:

```csharp
public class AppEntity : LSCoreEntity
{
    public long TenantId { get; set; }
}
```

Have your repositories constrain to `AppEntity` instead of `LSCoreEntity`. Mapping the extra field by default is awkward: `LSCoreEntityMap<T>.Map` is not virtual and `MapDefaultFields` is private, so the only hook is `Mapper`. An intermediate `AppEntityMap<T> : LSCoreEntityMap<T> where T : AppEntity` has to implement `Mapper` itself (mapping `TenantId`, then invoking a new abstract member for the entity-specific part).

### Adding global query filters

EF Core supports global query filters. You can add them in your `OnModelCreating`:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    base.OnModelCreating(modelBuilder);

    modelBuilder.Entity<Product>().HasQueryFilter(x => x.IsActive);
    modelBuilder.Entity<Product>().AddMap(new ProductMap());
}
```

Note that `LSCoreRepositoryBase` already filters on `IsActive` in its read methods, so adding a global query filter would create a (harmless) double filter in reads. The real side effect is on deletes: `GetForDelete` queries the same `DbSet`, so with an `IsActive` filter it no longer sees soft-deleted rows. Soft-deleting an already deleted id then throws `LSCoreNotFoundException` instead of being a no-op, and `HardDelete` by id can no longer purge soft-deleted rows. Use `IgnoreQueryFilters()` in overrides if that matters.
