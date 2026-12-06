# Repository

How `LSCoreRepositoryBase<TEntity>` reads, writes and soft-deletes entities, how it stamps the
audit fields, and how entity maps and the `LSCoreDbContext` base fit together.

**Packages:** `LSCore.Repository.Contracts` (`LSCoreEntity`, the entity/repository/map/DbContext
interfaces, `ILSCoreCurrentUserProvider`) and `LSCore.Repository` (`LSCoreRepositoryBase`,
`LSCoreEntityMap`, `LSCoreDbContext`, `LSCoreExtensions.AddMap`); see
[Architecture overview](../architecture/overview.md) for dependencies. Contracts depends on EF
Core because `ILSCoreEntityMap` uses `EntityTypeBuilder<TEntity>` and `ILSCoreDbContext` uses
`DbSet<T>`. Its `Microsoft.Extensions.Configuration.Abstractions` reference is unused but pinned
by `tests/LSCore.Architecture.Tests/DependencyContractTests.cs`, so removing it is a deliberate
dependency change.

Tests: `tests/LSCore.Repository.Tests`, against SQLite and in-memory EF Core contexts from
`tests/LSCore.TestKit`. They pin most of the edge cases below, warts included.

## LSCoreRepositoryBase

```csharp
public class LSCoreRepositoryBase<TEntity>(
    ILSCoreDbContext dbContext,
    ILSCoreCurrentUserProvider? currentUserProvider = null,
    TimeProvider? timeProvider = null
) : ILSCoreRepositoryBase<TEntity>
    where TEntity : LSCoreEntity
```

Every public member is `virtual`. Two protected virtual seams feed the audit stamping and can be
overridden instead of injected:

- `UtcNow`: `(timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime`. A fake
  `TimeProvider` makes `CreatedAt`/`UpdatedAt` exactly assertable in tests.
- `CurrentUserId`: `currentUserProvider?.CurrentUserId`. `ILSCoreCurrentUserProvider` exposes a
  single `long? CurrentUserId`. `LSCore.Repository` deliberately does not reference
  `LSCore.Auth`; the application composes them, typically with a provider over the scoped
  `LSCoreAuthContextEntity<long>` (see [Auth context](auth.md#auth-context)). With no provider,
  or a provider returning `null` (unauthenticated request, background job), the `*By` fields are
  left to the caller.

Both extra constructor parameters are optional, so a derived repository that passes only
`dbContext` keeps compiling; one that doesn't forward them silently loses `*By` stamping.

### Behaviour

Single-item overloads route to the collection overload (`Insert(e) => Insert([e])`). The
`IEnumerable<long> ids` delete overloads resolve entities through the private `GetForDelete`
helper. One timestamp is taken per call and shared by every entity in it.

| Operation | `IsActive` filter | Audit stamping | `SaveChanges()` | Throws |
|---|---|---|---|---|
| `Get(id)` | yes | – | no | `LSCoreNotFoundException` if `GetOrDefault` is `null` |
| `GetOrDefault(id)` | yes | – | no | – |
| `GetMultiple()` | yes, returns `IQueryable` | – | no | – |
| `Insert` | – | `CreatedAt = now` (always overwritten), `IsActive = true`, `CreatedBy` only if it is `0` | always | – |
| `Update` | **no** | `UpdatedAt = now`, `UpdatedBy` always overwritten when a user is known | always, even for an empty collection | `DbUpdateConcurrencyException` (EF) if the `Id` has no row |
| `UpdateOrInsert` | – | as `Insert` if `Id == 0`, else as `Update` | always | as `Update` |
| `SoftDelete` (entities) | skips already-inactive entities | `IsActive = false`, `UpdatedAt`, `UpdatedBy` | only if at least one entity was active | – |
| `SoftDelete` (ids) | **no** (via `GetForDelete`) | as above | as above | `LSCoreNotFoundException` if any id has no row |
| `HardDelete` (entities) | no | – | always, even for an empty collection | `DbUpdateException` (EF) if a foreign key restricts the delete |
| `HardDelete` (ids) | **no** (via `GetForDelete`) | – | always | `LSCoreNotFoundException` if any id has no row; as above |

The subtle parts:

- **`CreatedBy` vs `UpdatedBy`.** A caller-assigned `CreatedBy` wins, because inserting on behalf
  of someone else (imports, admin-created records) is legitimate and callers had to set it
  themselves before the provider existed. `UpdatedBy` is always overwritten: whatever it held
  describes the previous write.
- **`Update` uses EF Core's `UpdateRange`**, which attaches detached entities and marks every
  property modified. A detached entity built from a partial DTO writes defaults over the columns
  it did not populate, including `CreatedAt`, `CreatedBy` and `IsActive`.
- **`UpdateOrInsert`** treats `Id == 0` as new. Any other id, including a negative one, takes the
  update path. The insert path always adds a new row; it never revives a soft-deleted one.
- **`SoftDelete` (entities) attaches untracked entities.** An entity whose entry is `Detached`
  (loaded by another context, with `AsNoTracking()`, or built by hand) is set to `Unchanged`
  (that entity only, not its navigations) before the audit fields and `IsActive` are changed, so
  only those columns are written; unlike `Update` it does not mark every column modified. An
  entity whose key is already tracked by a different instance throws EF's
  `InvalidOperationException`, and one whose row does not exist (id 0 included) throws
  `DbUpdateConcurrencyException` on save. The id overloads load tracked
  entities through `GetForDelete`.
- **`GetForDelete(ids)`** collapses duplicates (`Distinct()`), returns `[]` for an empty list,
  queries the `DbSet` **without** the `IsActive` filter, and throws `LSCoreNotFoundException` if
  the number of rows found differs from the number of distinct ids. Ignoring `IsActive` is what
  makes soft-deleting an already deleted id a no-op rather than an error, and lets `HardDelete`
  purge soft-deleted rows by id. It is private: changing how deletes resolve ids means overriding
  the id-based overloads.
- **No soft-deleted reads.** There is no built-in way to read inactive rows through the base
  repository; override the read methods or query the `DbSet` directly.

### Saving and transactions

Every write calls `SaveChanges()` immediately (except the all-inactive `SoftDelete`), so there is
no unit-of-work batching across calls, and consumers never have to remember to save. The
repository never opens a transaction: a caller-supplied `Database.BeginTransaction()` can wrap
several calls; without one, an earlier write stays committed when a later call fails.
`SaveChanges()` saves the whole context, so pending changes from any other repository or code
sharing the scoped context are flushed by whichever call saves next.

## Entity maps

`LSCoreEntityMap<TEntity>` (`where TEntity : class, ILSCoreEntity`) has an abstract
`Action<EntityTypeBuilder<TEntity>> Mapper` and a non-virtual `Map(builder)` that:

1. unless constructed with `suppressDefaultMapping: true`, applies the default mapping:
   `HasKey(Id)`; `CreatedAt`, `CreatedBy`, `IsActive` required; `UpdatedAt`, `UpdatedBy`
   `IsRequired(false)`;
2. invokes `Mapper(builder)`;
3. returns the builder.

`CreatedBy` is mapped explicitly rather than left to EF's convention for a non-nullable `long`,
so the default mapping states both `*By` fields. With the default mapping suppressed the consumer
maps every field, `Id` included.

`LSCoreExtensions.AddMap(this EntityTypeBuilder<TEntity>, ILSCoreEntityMap<TEntity>)` (only
`where TEntity : class`) is sugar for `map.Map(builder)`; it is what the tests and TestKit use. A
method group `modelBuilder.Entity<T>(new Map().Map)` does not compile (CS0407: `Map` returns the
builder, `Entity<T>()` wants an `Action`).

## LSCoreDbContext

```csharp
public abstract class LSCoreDbContext<TContext>(DbContextOptions<TContext> options)
    : DbContext(options), ILSCoreDbContext
    where TContext : DbContext;
```

`DbContext` already satisfies `ILSCoreDbContext` (`Set<T>()`, `SaveChanges()`); the
self-referencing generic makes `DbContextOptions<TContext>` resolve to the concrete context. It
does **not** discover or apply entity maps: each map is wired explicitly in `OnModelCreating`.

## Design decisions

- **Contracts / implementation split.** Service layers can depend on `ILSCoreRepositoryBase<T>`
  and `LSCoreEntity` without the EF Core implementation package.
- **`ILSCoreDbContext` instead of `DbContext`.** Keeps the repository's surface to `Set<T>()` and
  `SaveChanges()` and lets tests substitute it (NSubstitute) and assert on `SaveChanges()` calls.
  It is not EF-free: `Set<T>()` returns `DbSet<T>`, so a substitute still has to hand back a set
  from a real (e.g. in-memory) context, as `LSCoreDbContextTests` does.
- **`SaveChanges()` in every write.** Simplicity over unit-of-work batching; see
  [Saving and transactions](#saving-and-transactions).
- **Constraint on the `LSCoreEntity` class, not `ILSCoreEntity`.** All entities share one
  property implementation, and the `new long Id` on `ILSCoreEntity` (shadowing
  `ILSCoreEntityBase.Id`) resolves cleanly: `LSCoreEntity.Id` implements both. Entity maps accept
  any `class, ILSCoreEntity`, so in practice entities should derive from `LSCoreEntity` to work
  with both.
- **Explicit map wiring, no scanning.** `OnModelCreating` shows exactly what is mapped, there is
  no reflection cost at startup, and maps from referenced assemblies are never picked up by
  surprise. No `IEntityTypeConfiguration<T>` integration either.
- **`ILSCoreEntityBase`** (just `Id`) is an extension point for consumers; nothing in `src/`
  consumes it.

## Extending

- A method available to every repository goes on `ILSCoreRepositoryBase` and
  `LSCoreRepositoryBase` (a public API change for both packages). Applications can instead derive
  an intermediate base class; it must forward `currentUserProvider` (and `timeProvider`) or `*By`
  stamping is lost.
- Async support would need a new interface and base class, and `ILSCoreDbContext` would need
  `SaveChangesAsync(CancellationToken)` (or a direct `DbContext` dependency).
- An intermediate entity class (e.g. with `TenantId`) cannot get default mapping for its extra
  fields through `LSCoreEntityMap`: `Map` is not virtual and the default-field mapping is private,
  so an intermediate map has to implement `Mapper` itself and expose a new abstract member for the
  entity-specific part.

## Known warts

- **Partial `Update` overwrites columns.** `UpdateRange` marks every property modified, so a
  detached entity built from a partial DTO writes defaults over `CreatedAt`, `CreatedBy`,
  `IsActive` and anything else it did not set. Load the entity first.
- **`Update` of a missing row** throws EF's `DbUpdateConcurrencyException`, not
  `LSCoreNotFoundException`, including via `UpdateOrInsert` with a non-zero id.
- **`Update` ignores `IsActive`**, so a soft-deleted entity can be updated and stays inactive.
- **Empty `Update`/`HardDelete` still save**, flushing anything else pending on the context.
- **Global `IsActive` query filters change delete semantics.** Reads just get a harmless double
  filter, but `GetForDelete` then no longer sees soft-deleted rows: soft-deleting an already
  deleted id throws `LSCoreNotFoundException` instead of being a no-op, and `HardDelete` by id
  cannot purge soft-deleted rows. Overrides need `IgnoreQueryFilters()`.
- **Dependent rows are not handled**: a restricting foreign key surfaces as EF's
  `DbUpdateException`.
