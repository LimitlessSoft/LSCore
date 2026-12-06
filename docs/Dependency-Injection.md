# LSCore Dependency Injection (Internal)

The `LSCore.DependencyInjection` package is the central service registration hub for the LSCore ecosystem. It scans application assemblies at startup, discovers types that match naming conventions, and registers them in the .NET dependency injection container automatically.

## NuGet Package

| Package | Version | Dependencies |
|---|---|---|
| `LSCore.DependencyInjection` | 10.0.0 | `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.11, `Microsoft.Extensions.Hosting.Abstractions` 10.0.11 |

Targets **.NET 10.0**.

---

## How It Works

### Entry Point

The primary API is an extension method on `IHostApplicationBuilder`:

```csharp
public static void AddLSCoreDependencyInjection(
    this IHostApplicationBuilder builder,
    string projectRootName,
    Action<LSCoreDependencyInjectionOptions>? options = null
)
```

**Parameters:**

- `projectRootName` -- The assembly-name prefix of the consuming project. The scanner keeps the `.dll` files from the application base directory whose assembly name starts with this value (`string.StartsWith`). For a DDD-structured project with assemblies like `MyProject.Api`, `MyProject.Contracts`, and `MyProject.Domain`, pass `"MyProject"`. An empty string matches every assembly; `null` throws `ArgumentNullException` -- lazily, when the default prefix predicate is first evaluated, so not at all if the options callback replaces the predicate.
- `options` -- Optional callback to customize scanning behavior.

**What happens at registration time:**

1. The calling assembly is added to the scan list (unless disabled).
2. Every `.dll` file in `AppDomain.CurrentDomain.BaseDirectory` is loaded with `Assembly.LoadFrom` -- **before** any filtering. Those whose assembly name matches the `projectRootName` prefix (or the custom predicate) are added to the scan list. Load failures are not caught, so a single unmanaged or truncated `.dll` in the output directory throws (`BadImageFormatException`) at startup even if the predicate would have rejected it.
3. Every type in the collected assemblies (deduplicated with `Distinct()`) is enumerated with `Assembly.GetTypes()` -- also unguarded, so an assembly with an unresolvable dependency throws `ReflectionTypeLoadException` -- and evaluated against three convention sets (all enabled by default). A type can match more than one convention and is then registered once per match:
   - Default conventions
   - LSCore mapper conventions
   - LSCore validator conventions

### Activation

After building the host, call `UseLSCoreDependencyInjection()` to populate the static service locator:

```csharp
public static void UseLSCoreDependencyInjection(this IHost host)
{
    Container.ServiceProvider = host.Services.GetService<IServiceProvider>();
}
```

This sets `Container.ServiceProvider`, a static reference. Call it right after `builder.Build()`: `LSCore.Mapper`'s `ToMapped<TSource, TDestination>()` / `ToMappedList<,>()` and `LSCore.Validation`'s `Validate<T>()` extensions resolve mappers and validators through it, and throw `InvalidOperationException` while it is still `null`.

---

## Convention-Based Registration

### 1. Default Conventions (Interface Matching)

Enabled by default. For every non-abstract, non-generic class, the scanner looks for an implemented interface whose `Type.Name` is exactly `I{ClassName}`. If found, the class is registered as a **transient** service against that interface only (other interfaces it implements are ignored).

```
MyService : IMyService  -->  services.AddTransient<IMyService, MyService>()
```

The comparison is on the short name only: namespaces are ignored (an interface from an unrelated namespace binds just as well), nested classes match by their short name, and two same-named classes in different namespaces both register against the same interface -- the last one registered wins for a single-service resolve, with no warning. Structs and interfaces are never registered.

### 2. LSCore Mapper Conventions

Enabled by default. For every non-abstract, non-generic class that implements an interface whose name contains `ILSCoreMapper`, the class is registered as a **singleton** against that closed interface.

```
UserDtoMapper : ILSCoreMapper<User, UserDto>  -->  services.AddSingleton(typeof(ILSCoreMapper<User, UserDto>), typeof(UserDtoMapper))
```

Registration against the closed interface is what makes `source.ToMapped<TSource, TDestination>()` (from `LSCore.Mapper.Domain`) work, since it resolves `ILSCoreMapper<TSource, TDestination>` exactly.

Caveats: the match is a substring test on the interface name, so any interface with `ILSCoreMapper` in its name is treated as a mapper; and only the *first* matching interface is used, so a class implementing two mapper interfaces is reachable through just one of them (which one depends on unspecified `GetInterfaces()` ordering).

### 3. LSCore Validator Conventions

Enabled by default. For every non-abstract, non-generic class whose inheritance chain contains a generic base type whose definition name contains `LSCoreValidatorBase`, the class is registered as a **singleton** against that closed generic base type (not against `ILSCoreValidator<T>`, because `Validate<T>()` resolves `LSCoreValidatorBase<T>`).

```
OrderValidator : LSCoreValidatorBase<Order>  -->  services.AddSingleton(typeof(LSCoreValidatorBase<Order>), typeof(OrderValidator))
```

The scanner walks the inheritance chain, so validators can extend intermediate base classes. It stops at the *nearest* matching base, so a user-defined generic base class with `LSCoreValidatorBase` in its name captures the registration and `LSCoreValidatorBase<T>` itself is never registered. Two validators for the same `T` are not an error; `Validate()` silently gets the last one registered.

---

## Service Lifetimes Summary

| Convention | Lifetime |
|---|---|
| Default (interface matching) | Transient |
| LSCore Mappers | Singleton |
| LSCore Validators | Singleton |

A class that matches two conventions (e.g. `OrderValidator : LSCoreValidatorBase<Order>, IOrderValidator`) is registered twice, under two service types and two lifetimes, so resolving it through the interface yields a different instance than the one `Validate()` uses.

---

## Scanning Options

The `LSCoreDependencyInjectionOptions` object exposes a `Scan` property of type `LSCoreDependencyInjectionScanningOptions`. Every method writes straight to process-wide static state (see [Internal Architecture](#internal-architecture)), so a setting stays in force for every later `AddLSCoreDependencyInjection` call in the process and there is no way to re-enable a disabled convention. Available customizations:

### DisableDefaultConventions()

Turn off the `I{ClassName}` interface-matching scan.

```csharp
builder.AddLSCoreDependencyInjection("MyProject", opts =>
{
    opts.Scan.DisableDefaultConventions();
});
```

### DisableCallingAssembly()

Exclude the assembly that calls `AddLSCoreDependencyInjection` from the scan list.

```csharp
opts.Scan.DisableCallingAssembly();
```

### DisableLSCoreDtoMappers()

Skip automatic registration of `ILSCoreMapper` implementations.

```csharp
opts.Scan.DisableLSCoreDtoMappers();
```

### DisableLSCoreValidators()

Skip automatic registration of `LSCoreValidatorBase<T>` implementations.

```csharp
opts.Scan.DisableLSCoreValidators();
```

### SetShouldScanAssemblyPredicate(Func\<Assembly, bool\>)

Replace the assembly filter predicate. By default, the predicate matches assemblies whose name starts with `projectRootName`. This method overrides that predicate entirely -- include the `projectRootName` check yourself if you still want it. (The method's XML doc says the rule is applied *after* the default one; that is wrong: `AddLSCoreDependencyInjection` installs the prefix predicate first and then invokes the options callback, which overwrites it.)

```csharp
opts.Scan.SetShouldScanAssemblyPredicate(
    assembly => assembly.GetName().Name!.StartsWith("MyProject")
                || assembly.GetName().Name!.StartsWith("SharedLib")
);
```

---

## Static Service Locator

The `Container` class holds a static `IServiceProvider` reference:

```csharp
public static class Container
{
    public static IServiceProvider? ServiceProvider { get; set; }
}
```

This is set by `UseLSCoreDependencyInjection()`, which stores the `IServiceProvider` resolved from `host.Services` -- the **root** provider, never a request scope. Singleton and transient services resolve through it; scoped services cannot be resolved correctly (with scope validation on, it throws). Mappers and validators are singletons, so `ToMapped()` and `Validate()` are unaffected.

Beyond those extensions it should only be used in edge cases where constructor injection is not available (e.g., static helper methods or framework extension points). Prefer constructor injection in all normal application code.

---

## Internal Architecture

The module uses an internal `Constants` class to hold configuration state during the registration phase:

```csharp
internal static class Constants
{
    internal static LSCoreDependencyInjectionConfiguration Configuration { get; } = new();

    public static bool WithDefaultConventions { get; set; } = true;
    public static bool IncludeCallingAssembly { get; set; } = true;
    public static bool IncludeLSCoreMappers { get; set; } = true;
    public static bool IncludeLSCoreValidators { get; set; } = true;
    public static Func<Assembly, bool>? ShouldScanAssemblyPredicate { get; set; }
}
```

`LSCoreDependencyInjectionConfiguration` simply holds the list of assemblies to scan:

```csharp
internal class LSCoreDependencyInjectionConfiguration
{
    public List<Assembly> AssembliesToBeScanned { get; set; } = [];
}
```

The scanning options class (`LSCoreDependencyInjectionScanningOptions`) is a public facade that mutates the internal `Constants` fields.

Because all of this is static and never reset:

- A second `AddLSCoreDependencyInjection` call appends to the assembly list the first one left behind. `Distinct()` stops an assembly from being scanned twice within one call, but calling it twice on the same builder registers every service twice, and a second builder in the same process (e.g. several test hosts) gets registrations for assemblies it never asked for.
- Options set for one builder still apply to the next.
- `AssembliesToBeScanned` is an unsynchronised `List<Assembly>`, so hosts starting concurrently in one process can race on it.

The package grants `InternalsVisibleTo` to `LSCore.DependencyInjection.Tests` and `LSCore.TestKit` so tests can reset this state between runs. This behavior is pinned by `tests/LSCore.DependencyInjection.Tests/GlobalStateTests.cs`.

---

## How Modules Register Themselves

The scanner targets the **consuming application's** assemblies. LSCore's own packages (`LSCore.*`) are not picked up unless the predicate is widened to include them, so each LSCore module registers its services explicitly through its `builder.Add{Feature}()` / `app.Use{Feature}()` extensions (e.g. `AddLSCoreAuthUserPass`, `UseLSCoreExceptionsHandler`), and adding a service to an LSCore module means registering it there.

For application code, no explicit registration call is needed as long as:

1. The assembly is output to the application's base directory (or is the calling assembly).
2. The assembly name matches the scan predicate (starts with the `projectRootName`).
3. Types follow one of the three naming conventions.

...the DI scanner picks them up automatically. Adding a new application service is as simple as creating a class and its interface with the conventional naming pattern.

---

## Full Setup Example

```csharp
using LSCore.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

// Scan all assemblies starting with "MyProject" and the calling assembly
builder.AddLSCoreDependencyInjection("MyProject");

// ... other service registrations ...

var app = builder.Build();

// Populate the static service locator (required for ToMapped() / Validate())
app.UseLSCoreDependencyInjection();

app.Run();
```

### With custom options

```csharp
builder.AddLSCoreDependencyInjection("MyProject", opts =>
{
    // Also scan assemblies starting with "SharedLib"
    opts.Scan.SetShouldScanAssemblyPredicate(
        a => a.GetName().Name!.StartsWith("MyProject")
             || a.GetName().Name!.StartsWith("SharedLib")
    );

    // Disable validator auto-registration (registering them manually)
    opts.Scan.DisableLSCoreValidators();
});
```
