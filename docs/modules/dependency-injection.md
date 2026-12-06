# Dependency Injection

How `LSCore.DependencyInjection` scans application assemblies and registers types by naming
convention, the static `Container` service locator, and the extension-method pattern that
Mapper and Validation build on it.

**Package:** `LSCore.DependencyInjection` (source in `src/LSCore.DependencyInjection/`); its
dependencies are in the graph in [Architecture overview](../architecture/overview.md).

## Entry points

| Method | Extends | Does |
|---|---|---|
| `AddLSCoreDependencyInjection(string projectRootName, Action<LSCoreDependencyInjectionOptions>? options = null)` | `IHostApplicationBuilder` | Scans assemblies and registers matching types |
| `UseLSCoreDependencyInjection()` | `IHost` | Sets `Container.ServiceProvider = host.Services.GetService<IServiceProvider>()` |

`projectRootName` is an assembly-name prefix (`string.StartsWith`): `"MyProject"` covers
`MyProject.Api`, `MyProject.Domain`, and so on. An empty string matches every assembly. `null`
throws `ArgumentNullException`, but lazily: only when the default prefix predicate is first
evaluated, so not at all if the options callback replaces the predicate.

## Scanning

`AddLSCoreDependencyInjection` runs these steps in order:

1. The default prefix predicate is installed, **then** the `options` callback runs, so a
   predicate set in the callback replaces the prefix check rather than adding to it.
2. The calling assembly is added to the scan list (unless `DisableCallingAssembly()`).
3. Every `.dll` in `AppDomain.CurrentDomain.BaseDirectory` is loaded with `Assembly.LoadFrom`
   **before** filtering; those the predicate accepts are added to the scan list. Load failures
   are not caught (see [Known warts](#known-warts)).
4. Every type in the deduplicated (`Distinct()`) assemblies is enumerated with
   `Assembly.GetTypes()` and evaluated against the three conventions below. A type that
   matches several conventions is registered once per match.

The scanner targets the **consuming application's** assemblies. LSCore's own `LSCore.*`
packages are not scanned unless the predicate is widened, so each LSCore module registers its
own services explicitly in its `Add{Feature}()` extension.

### Conventions

All three consider only non-abstract, non-generic classes, and all three are enabled by default.

| Convention | Match | Registered as | Lifetime | Disabled by |
|---|---|---|---|---|
| Default | Implements an interface whose `Type.Name` is exactly `I{ClassName}` | That interface only (other interfaces ignored) | Transient | `DisableDefaultConventions()` |
| Mapper | Implements an interface whose name **contains** `ILSCoreMapper` | The **first** such interface from `GetInterfaces()` (closed generic) | Singleton | `DisableLSCoreDtoMappers()` |
| Validator | Inheritance chain contains a generic base whose definition name **contains** `LSCoreValidatorBase` | The **nearest** such closed base type (not `ILSCoreValidator<T>`) | Singleton | `DisableLSCoreValidators()` |

The Mapper and Validator conventions match on type-name strings rather than
`typeof(ILSCoreMapper<,>)` / `typeof(LSCoreValidatorBase<>)` because `LSCore.DependencyInjection`
does not reference the Mapper or Validation packages; they reference it, and the reverse
reference would be circular.

Registering mappers against the closed `ILSCoreMapper<TSource, TDestination>` and validators
against the closed `LSCoreValidatorBase<T>` is what lets the service-locator extensions below
resolve them by exact type.

## Options and global state

`LSCoreDependencyInjectionOptions.Scan` (`LSCoreDependencyInjectionScanningOptions`) exposes
`DisableDefaultConventions()`, `DisableCallingAssembly()`, `DisableLSCoreDtoMappers()`,
`DisableLSCoreValidators()` and `SetShouldScanAssemblyPredicate(Func<Assembly, bool>)`.

These methods are a facade over the internal static `Constants` class, which holds the
convention flags (`WithDefaultConventions`, `IncludeCallingAssembly`, `IncludeLSCoreMappers`,
`IncludeLSCoreValidators`), the `ShouldScanAssemblyPredicate`, and a
`LSCoreDependencyInjectionConfiguration` whose `AssembliesToBeScanned` is a plain
`List<Assembly>`. Nothing resets this state, which is the root of most of the warts below.
The package grants `InternalsVisibleTo` to `LSCore.DependencyInjection.Tests` and
`LSCore.TestKit` so tests can reset it between runs.

## Static service locator

```csharp
public static class Container
{
    public static IServiceProvider? ServiceProvider { get; set; }
}
```

`UseLSCoreDependencyInjection()` stores the **root** provider from `host.Services`, never a
request scope. Singleton and transient services resolve through it; scoped services cannot be
resolved correctly (with scope validation on, it throws). It exists for the extension methods
below; application code should use constructor injection.

### Service-locator extensions

`LSCore.Mapper.Domain` (`ToMapped`, `ToMappedList`) and `LSCore.Validation.Domain`
(`Validate`) follow the same pattern, which is what lets callers write `source.ToMapped<A, B>()`
or `request.Validate()` without injecting anything:

1. **Guard.** If `Container.ServiceProvider` is `null` (`UseLSCoreDependencyInjection()` not
   called yet), throw `InvalidOperationException` telling the caller to call
   `IHost.UseLSCoreDependencyInjection()` right after building the app.
2. **Resolve** the closed generic service type built from the **compile-time type arguments**
   with `GetService` (not `GetRequiredService`). The runtime type of the argument is never
   consulted, and `GetService` applies no variance.
3. **Missing registration.** If the result is `null`, throw `InvalidOperationException` naming
   the missing type and pointing at assembly scanning.
4. **Invoke** the resolved instance.

Mappers and validators are registered as singletons, so resolving them from the root provider
is safe, but any dependency they take through their constructor is captured for the life of
the process (a transient becomes a de-facto singleton) and a scoped one cannot be resolved
correctly at all. The trade-off is a static
dependency that makes the extension methods harder to unit-test in isolation; the mapper and
validator classes themselves are plain classes and test normally.

Module-specific behaviour: [Mapper](mapper.md#resolution), [Validation](validation.md#validate).

## Adding a convention

A new convention is a private `AddServicesFollowing…Conventions(builder, type)` method in
`HostApplicationBuilderExtensions.cs`, a flag in `Constants`, and a `Disable…()` method on
`LSCoreDependencyInjectionScanningOptions` (a public API change, so the
`LSCore.DependencyInjection.verified.txt` snapshot is updated in the same PR). A scoped
convention would not work with the service-locator extensions, which resolve from the root
provider; that would need a scope per call, a significant architectural change.

## Known warts

Global-state behaviour is pinned by `tests/LSCore.DependencyInjection.Tests/GlobalStateTests.cs`.

- **Options are process-wide and permanent.** Every scanning option writes to static state, so
  it stays in force for every later `AddLSCoreDependencyInjection` call in the process, and a
  disabled convention cannot be re-enabled.
- **The scan list accumulates.** A second `AddLSCoreDependencyInjection` call appends to the
  list the first left behind. `Distinct()` prevents double scanning within one call, but calling
  it twice on one builder registers every service twice, and a second builder in the same
  process (several test hosts) gets registrations for assemblies it never asked for.
- **Not thread-safe.** `AssembliesToBeScanned` is an unsynchronised `List<Assembly>`; hosts
  starting concurrently in one process can race on it.
- **Load and reflection failures are fatal.** Every `.dll` in the base directory is loaded
  before the predicate runs, so one unmanaged or truncated `.dll` throws
  `BadImageFormatException` at startup even if the predicate would have rejected it.
  `GetTypes()` is unguarded too: an assembly with an unresolvable dependency throws
  `ReflectionTypeLoadException`.
- **Stale XML docs** in `LSCoreDependencyInjectionScanningOptions.cs`:
  `SetShouldScanAssemblyPredicate` says the rule is applied *after* the default one (it replaces
  the default prefix predicate entirely); `DisableLSCoreDtoMappers` describes
  `ILSCoreDtoMapper` and a `source.ToDto<,>()` method (the names are `ILSCoreMapper` and
  `ToMapped`); `DisableLSCoreValidators` points at "LSCore.Domain" and
  "LSCoreHandleExceptionMiddleware" (the names are `LSCore.Validation.Domain` and
  `LSCoreExceptionsHandleMiddleware`).
- **Default convention matches short names only.** Namespaces are ignored (an interface from an
  unrelated namespace binds), nested classes match by short name, and two same-named classes in
  different namespaces both register against the same interface: the last registration wins for
  a single-service resolve, with no warning.
- **Mapper convention is a substring match on the first interface.** Any interface with
  `ILSCoreMapper` in its name counts, and a class implementing two mapper interfaces is
  reachable through only one of them (which one depends on unspecified `GetInterfaces()`
  ordering).
- **Validator convention stops at the nearest match.** A user-defined generic base whose name
  contains `LSCoreValidatorBase` captures the registration, and `LSCoreValidatorBase<T>` itself
  is never registered. Two validators for the same `T` are not an error; the last registered
  wins.
- **Double registration across conventions.** A class matching two conventions (e.g.
  `OrderValidator : LSCoreValidatorBase<Order>, IOrderValidator`) is registered under two
  service types with two lifetimes, so the instance resolved through the interface is not the
  one `Validate()` uses.
