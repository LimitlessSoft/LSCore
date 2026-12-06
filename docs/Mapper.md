# LSCore Mapper -- Internal Documentation

This document is intended for contributors to the LSCore project. It covers the implementation details, design decisions, and extension points of the Mapper module.

## Module Structure

The mapper module is split across two projects:

```
src/LSCore.Mapper/
  LSCore.Mapper.Contracts/        # Interface only -- no dependencies
    ILSCoreMapper.cs
    LSCore.Mapper.Contracts.csproj
  LSCore.Mapper.Domain/           # Extension methods -- depends on Contracts + DependencyInjection
    Extensions.cs
    LSCore.Mapper.Domain.csproj
```

### Dependency graph

```
LSCore.Mapper.Contracts   (standalone, zero project references)
        ^
        |
LSCore.Mapper.Domain  -->  LSCore.DependencyInjection
```

`LSCore.Mapper.Contracts` has no project or package references beyond the .NET 10.0 SDK. This is deliberate -- consumer projects that only need to define mapper implementations can reference `Contracts` without pulling in the DI infrastructure.

`LSCore.Mapper.Domain` references both `Contracts` and `LSCore.DependencyInjection`. It provides the runtime extension methods (`ToMapped`, `ToMappedList`) that resolve mapper instances from the DI container.

## How Mapping Works at Runtime

### Resolution path

When calling `source.ToMapped<TSource, TDestination>()`, the following steps occur:

1. **Service provider check.** The method reads `Container.ServiceProvider` (a static property on `LSCore.DependencyInjection.Container`). If null, it throws `InvalidOperationException` immediately with a message directing the developer to call `IHost.UseLSCoreDependencyInjection()`.

2. **Mapper lookup.** The method calls `Container.ServiceProvider.GetService(typeof(ILSCoreMapper<TSource, TDestination>))` and casts the result to `ILSCoreMapper<TSource, TDestination>?`. If null (no registration found), it throws `InvalidOperationException` with a message naming the missing mapper's full source and destination type names and pointing at assembly scanning.

3. **Mapping invocation.** The resolved mapper's `ToMapped(source)` method is called, and the result is returned.

There is no guarding around the call: a `null` source is passed straight to the mapper, a `null` result is returned as-is (despite the non-nullable signature), and an exception thrown by the mapper propagates unwrapped. `TDestination` cannot be inferred, so both type arguments are always written at the call site; the lookup uses those explicit type arguments, never the runtime type of `source` (pinned by `ToMappedTests` and `VarianceTests`).

### Relevant source (Extensions.cs)

```csharp
public static TDestination ToMapped<TSource, TDestination>(this TSource source)
    where TSource : class
    where TDestination : class
{
    if (Container.ServiceProvider == null)
        throw new InvalidOperationException(
            "To be able to use ToMapped method, you must call IHost.UseLSCoreDependencyInjection() as first method after you build application."
        );

    var dtoMapper = (ILSCoreMapper<TSource, TDestination>?)
        Container.ServiceProvider.GetService(typeof(ILSCoreMapper<TSource, TDestination>));
    if (dtoMapper == null)
        throw new InvalidOperationException(
            $"No mapper registered for <{typeof(TSource).FullName}, {typeof(TDestination).FullName}>. "
                + "Ensure a class implementing ILSCoreMapper<,> for these types exists in a scanned assembly."
        );

    return dtoMapper.ToMapped(source);
}
```

### Collection mapping

`ToMappedList` is a thin wrapper that applies `ToMapped` to each element in an `IEnumerable<TSource>` via LINQ `Select` and materializes the result as a `List<TDestination>`:

```csharp
public static List<TDestination> ToMappedList<TSource, TDestination>(
    this IEnumerable<TSource> sender
)
    where TSource : class
    where TDestination : class =>
    sender.Select(entity => entity.ToMapped<TSource, TDestination>()).ToList();
```

The source is enumerated exactly once, and an empty source never touches the container. Each call within the `Select` goes through the same resolution path, meaning the mapper singleton is resolved from the container once per element. Because mappers are registered as singletons, the `GetService` call returns the same cached instance each time -- the per-element cost is the service lookup overhead, not object allocation.

## How Registration Works

Mapper registration is not handled inside the Mapper module itself. It lives in `LSCore.DependencyInjection.HostApplicationBuilderExtensions` and is triggered during assembly scanning.

### Scanning logic (HostApplicationBuilderExtensions.cs)

The `InitializeLSCoreDependencyInjection` method iterates over all types in the scanned assemblies. For each type, if the `IncludeLSCoreMappers` flag is true (the default), it calls `AddServicesFollowingLSCoreMapperConventions`:

```csharp
private static void AddServicesFollowingLSCoreMapperConventions(
    this IHostApplicationBuilder builder,
    Type? type
)
{
    if (type is not { IsClass: true } || type.IsAbstract || type.IsGenericType)
        return;

    var @interface = type.GetInterfaces().FirstOrDefault(x => x.Name.Contains("ILSCoreMapper"));
    if (@interface == null)
        return;

    builder.Services.AddSingleton(@interface, type);
}
```

### Registration rules

- Only concrete, non-abstract, non-generic classes are considered.
- The class must implement an interface whose name contains `"ILSCoreMapper"`.
- The matching interface (the closed generic form, e.g., `ILSCoreMapper<ProductEntity, ProductDto>`) is used as the service type.
- Only the **first** matching interface is registered (`FirstOrDefault`). A class implementing several `ILSCoreMapper<,>` closings gets registered for just one of them, and `ToMapped` for the others fails with "No mapper registered". Use one mapper class per source/destination pair.
- Lookup is by exact closed type. Although the interface is declared `ILSCoreMapper<in TSource, out TDestination>`, `GetService` does not apply variance, so `ToMapped<TSource, TDestination>` must be called with exactly the type arguments the mapper implements.
- The registration lifetime is **singleton**. This means mapper classes must be stateless or thread-safe.
- Interface matching uses `string.Contains("ILSCoreMapper")` rather than a strict type comparison. This is a pragmatic choice that avoids needing a direct assembly reference to `LSCore.Mapper.Contracts` from the DI project, but it means any interface with "ILSCoreMapper" in its name would match.

### Scanning scope

Assemblies are scanned if their name starts with the `projectRootName` passed to `AddLSCoreDependencyInjection`. For example, `AddLSCoreDependencyInjection("MyProject")` scans all DLLs in the application base directory whose assembly name starts with `"MyProject"`. This covers a typical DDD project layout where assemblies follow a naming convention like `MyProject.Api`, `MyProject.Domain`, `MyProject.Contracts`, etc.

The calling assembly is also included by default (can be disabled via `options.Scan.DisableCallingAssembly()`). Mapper scanning as a whole can be turned off with `options.Scan.DisableLSCoreDtoMappers()`, which clears `IncludeLSCoreMappers`.

## Design Decisions

### Why explicit mapping classes instead of attribute-based or convention-based mapping?

LSCore Mapper deliberately avoids reflection-based property copying (like AutoMapper profiles). Each mapper is a plain C# class with an explicit `ToMapped` method. This means:

- The mapping logic is visible, debuggable, and refactorable.
- There is no hidden runtime behavior -- what you write is what executes.
- Compile-time safety for property assignments.
- No performance overhead from expression compilation or reflection.

The tradeoff is more boilerplate for simple property-to-property copies, but the team chose clarity over conciseness.

### Why singletons?

Mappers are registered as singletons because they are expected to be stateless transformation functions. A mapper takes a source object and returns a new destination object with no side effects. Singleton lifetime avoids per-request allocation and is consistent with this expectation.

Mappers are created by the container, so they can take constructor dependencies -- but as singletons resolved from the root provider. A transient dependency (every default-convention `I{ClassName}` service is transient) is captured for the life of the process, and a scoped one cannot be resolved correctly at all. `ToMapped` takes only the source object, so request-scoped data has to travel on the source or the mapping has to be done outside `ILSCoreMapper`.

### Why a static service provider?

The `Container.ServiceProvider` static property enables the `ToMapped` extension method to resolve mappers without requiring the caller to inject `IServiceProvider` or the mapper itself. This makes the API ergonomic -- you can call `.ToMapped<A, B>()` on any object from any layer.

The cost is a static dependency on the container, which makes the extension methods harder to unit test in isolation. In practice, mapper classes themselves are trivially testable (they are just classes implementing an interface), and the extension methods are thin wrappers.

### Why the Contracts/Domain split?

The two-project split follows the same pattern used elsewhere in LSCore:

- **Contracts** contains only the interface definition with zero dependencies. Projects that define mappers reference only this package, keeping their dependency footprint minimal.
- **Domain** contains the runtime implementation (extension methods) and depends on the DI infrastructure. Projects that invoke mapping reference this package.

This separation supports layered architectures where the domain/contracts layer should not depend on infrastructure concerns.

## How to Extend

### Adding a new mapper

1. Create a class that implements `ILSCoreMapper<TSource, TDestination>`.
2. Place it in an assembly whose name starts with your project root name (as passed to `AddLSCoreDependencyInjection`).
3. No further registration is needed -- the assembly scanner picks it up automatically.

### Adding new extension methods

To add convenience methods (e.g., `ToMappedArray`, `ToMappedDictionary`), add them to `LSCore.Mapper.Domain.Extensions`. Follow the same pattern: resolve the mapper from `Container.ServiceProvider`, call `ToMapped`, and compose the result.

### Supporting async mapping

The current `ILSCoreMapper` interface is synchronous. To support async mappers, you would need to:

1. Define a new interface (e.g., `ILSCoreAsyncMapper<TSource, TDestination>`) with a `Task<TDestination> ToMappedAsync(TSource source)` method.
2. Add a scanning convention in `HostApplicationBuilderExtensions` to register it.
3. Add async extension methods in `Extensions.cs`.

### Changing mapper lifetime

If you need scoped mappers (e.g., a mapper that depends on `HttpContext` or a database context), modify the `AddServicesFollowingLSCoreMapperConventions` method in `HostApplicationBuilderExtensions.cs` to use `AddScoped` instead of `AddSingleton`. Be aware that the static `Container.ServiceProvider` resolves from the root provider, so scoped services would require creating a scope -- this would be a significant architectural change.

## File Reference

| File | Path | Purpose |
|---|---|---|
| `ILSCoreMapper.cs` | `src/LSCore.Mapper/LSCore.Mapper.Contracts/` | Defines the mapper interface |
| `Extensions.cs` | `src/LSCore.Mapper/LSCore.Mapper.Domain/` | Extension methods for invoking mappers |
| `HostApplicationBuilderExtensions.cs` | `src/LSCore.DependencyInjection/` | Assembly scanning and DI registration |
| `Container.cs` | `src/LSCore.DependencyInjection/` | Static service provider used at runtime |
| `Constants.cs` | `src/LSCore.DependencyInjection/` | Scanning flags (including `IncludeLSCoreMappers`) |
