# LSCore Architecture

This document describes the high-level architecture, module structure, and design principles behind LSCore -- a collection of .NET 10.0 libraries that simplify building ASP.NET Core APIs.

---

## High-Level Architecture

```
Consumer application (your own app, or one of src/SampleApps/*)
        |
        v
Feature modules                                         also depend on
  Auth.Key | Auth.UserPass | Auth.Role | Auth.Permission  --> LSCore.Auth.Contracts
  ApiClient.Rest (+ .DependencyInjection)                 --> LSCore.Auth.Key.Contracts
  Mapper | Validation                                     --> LSCore.DependencyInjection
  SortAndPage | Repository                                    (convention-based DI scanner)
        |
        v
Foundation
  LSCore.Exceptions  <-- depended on by every feature module except Mapper
  LSCore.Exceptions.DependencyInjection  (middleware the consumer adds)

Standalone (no LSCore dependencies, no LSCore dependents)
  LSCore.Logging | LSCore.Common.Contracts | LSCore.Common.Extensions

Not shipped
  LSCore.Build (release build aggregator)
```

Read each arrow as "depends on". The per-project graph is below.

---

## Module Dependency Graph

Each arrow reads "depends on":

```
LSCore.ApiClient.Rest.DI -----> LSCore.ApiClient.Rest
LSCore.ApiClient.Rest ---------> LSCore.Auth.Key.Contracts
                                 LSCore.Exceptions

LSCore.Auth.Key.DI ------------> LSCore.Auth.Key.Contracts
LSCore.Auth.Key.Contracts -----> LSCore.Auth.Contracts
                                 LSCore.Exceptions

LSCore.Auth.UserPass.DI -------> LSCore.Auth.UserPass.Contracts   (not Domain)
                                 (NuGet: MS.AspNetCore.Authentication.JwtBearer)
LSCore.Auth.UserPass.Domain ---> LSCore.Auth.UserPass.Contracts
                                 (NuGet: BCrypt.Net-Next, MS.Extensions.Logging.Abstractions,
                                  System.IdentityModel.Tokens.Jwt)
LSCore.Auth.UserPass.Contracts > LSCore.Auth.Contracts
                                 LSCore.Exceptions
                                 (NuGet: Microsoft.IdentityModel.Tokens)

LSCore.Auth.Role.DI -----------> LSCore.Auth.Role.Contracts
                                 LSCore.Auth.Role.Domain
LSCore.Auth.Role.Domain -------> LSCore.Auth.Role.Contracts
LSCore.Auth.Role.Contracts ----> LSCore.Auth.Contracts
                                 LSCore.Exceptions

LSCore.Auth.Permission.DI -----> LSCore.Auth.Permission.Contracts
                                 LSCore.Auth.Permission.Domain
LSCore.Auth.Permission.Domain -> LSCore.Auth.Permission.Contracts
LSCore.Auth.Permission.Contracts > LSCore.Auth.Contracts
                                   LSCore.Exceptions

LSCore.Exceptions.DI ----------> LSCore.Exceptions

LSCore.Mapper.Domain ----------> LSCore.Mapper.Contracts
                                 LSCore.DependencyInjection
LSCore.Mapper.Contracts -------> (no dependencies)

LSCore.SortAndPage.Domain -----> LSCore.SortAndPage.Contracts
                                 LSCore.Exceptions
LSCore.SortAndPage.Contracts --> LSCore.Exceptions

LSCore.Validation.Domain ------> LSCore.Validation.Contracts
                                 LSCore.DependencyInjection
                                 LSCore.Exceptions
                                 (NuGet: FluentValidation, Newtonsoft.Json)
LSCore.Validation.Contracts ---> (no dependencies)

LSCore.Repository --------------> LSCore.Repository.Contracts
                                   LSCore.Exceptions
LSCore.Repository.Contracts ----> (NuGet: EF Core 10, MS.Configuration.Abstractions)

LSCore.DependencyInjection -----> (NuGet: MS.DependencyInjection.Abstractions)
                                   (NuGet: MS.Hosting.Abstractions)

LSCore.Common.Contracts --------> (no dependencies)
LSCore.Common.Extensions -------> (no dependencies)
LSCore.Logging -----------------> (FrameworkRef: Microsoft.AspNetCore.App)
LSCore.Exceptions --------------> (no dependencies)
LSCore.Auth.Contracts ----------> (FrameworkRef: Microsoft.AspNetCore.App)
```

Every `*.DependencyInjection` package except `LSCore.DependencyInjection` itself also carries a
`FrameworkReference` to `Microsoft.AspNetCore.App`. `LSCore.Build` (not shipped) references 24 of
the 28 packages directly; see [Build and Release](Build-and-Release.md).

---

## The Contracts / Domain / DependencyInjection Layering Pattern

LSCore modules follow a consistent three-layer decomposition. Not every module has all three layers, but the pattern is uniform wherever it applies.

### Layer Definitions

| Layer | Naming Convention | Purpose | What Lives Here |
|---|---|---|---|
| **Contracts** | `LSCore.{Module}.Contracts` | Interface definitions and data models. No implementation logic. | Interfaces (e.g. `ILSCoreMapper<T,U>`), request/response DTOs, configuration classes, attributes, constants. |
| **Domain** | `LSCore.{Module}.Domain` | Implementation of the contracts. Contains the actual business logic. | Concrete classes that implement contract interfaces, extension methods that wire up functionality, helpers. |
| **DependencyInjection** | `LSCore.{Module}.DependencyInjection` | ASP.NET Core integration glue. Registers services and middleware. | `Extensions` classes with `Add*()` and `Use*()` methods, middleware classes, DI wiring. |

### Dependency Rules

```
DependencyInjection -----> Contracts + Domain
                           (references both, wires them together)

Domain ------------------> Contracts
                           (implements the interfaces)

Contracts ---------------> (external packages only, no LSCore project refs)
                           (except shared contracts like LSCore.Auth.Contracts,
                            LSCore.Exceptions)
```

The key principle: **Contracts never depend on Domain or DependencyInjection, and Domain never depends on DependencyInjection.** The shared `LSCore.DependencyInjection` package is not a feature's DI layer and is exempt: `LSCore.Mapper.Domain` and `LSCore.Validation.Domain` depend on it. `tests/LSCore.Architecture.Tests` enforces both rules (along with an acyclic project graph and no references to sample apps), so a violation fails CI. This ensures that consuming applications can reference only the Contracts package to code against interfaces, then pull in Domain and DependencyInjection at the composition root.

### Example: Auth.Permission Module

```
LSCore.Auth.Permission.Contracts     <-- interfaces, attributes
    |
    +<--- LSCore.Auth.Permission.Domain      <-- LSCoreAuthPermissionManager
    |
    +<--- LSCore.Auth.Permission.DependencyInjection  <-- middleware, Extensions.cs
              (also depends on Domain)
```

### Variations

Some modules use only two layers:

- **Contracts + Domain** (no DI layer): Mapper, SortAndPage, Validation. Mapper and Validation register via the central `LSCore.DependencyInjection` scanner rather than their own DI package; SortAndPage needs no registration at all (plain extension methods on `IQueryable<T>`).
- **Contracts + implementation** (implementation not suffixed `.Domain`): Repository -- `LSCore.Repository.Contracts` and `LSCore.Repository`.
- **Contracts + DI** (no Domain): `LSCore.Auth.Key`.
- **Single project** (no layers): `LSCore.Logging`, `LSCore.DependencyInjection`. These are foundational packages small enough not to need decomposition.
- **Implementation + DI** (no Contracts): `LSCore.Exceptions` has the exception classes directly, with a separate DI project for the middleware; `LSCore.ApiClient.Rest` likewise, with `LSCore.ApiClient.Rest.DependencyInjection`.
- **Split by kind, not layer**: `LSCore.Common.Contracts` and `LSCore.Common.Extensions`, two small dependency-free packages.

---

## How Modules Are Structured

### Typical Module Layout

```
src/LSCore.Auth/
    LSCore.Auth.Contracts/                 <-- shared auth interfaces
    LSCore.Auth.UserPass.Contracts/        <-- UserPass interfaces
    LSCore.Auth.UserPass.Domain/           <-- UserPass implementations
    LSCore.Auth.UserPass.DependencyInjection/  <-- UserPass ASP.NET wiring
    LSCore.Auth.Key.Contracts/             <-- Key auth interfaces
    LSCore.Auth.Key.DependencyInjection/   <-- Key auth ASP.NET wiring
    LSCore.Auth.Role.Contracts/
    LSCore.Auth.Role.Domain/
    LSCore.Auth.Role.DependencyInjection/
    LSCore.Auth.Permission.Contracts/
    LSCore.Auth.Permission.Domain/
    LSCore.Auth.Permission.DependencyInjection/
```

Each sub-module within `LSCore.Auth` is an independently publishable NuGet package. Consumers install only the auth strategies they need.

### Consumer Usage Pattern

1. Reference the **Contracts** package to code against interfaces.
2. Reference the **Domain** package for implementation.
3. Reference the **DependencyInjection** package and call `Add*()` / `Use*()` in `Program.cs`.

```csharp
// Program.cs
builder.AddLSCoreAuthUserPass<Guid, MyAuthManager, MyIdentityRepo>(config);
var app = builder.Build();
app.UseLSCoreAuthUserPass<Guid>();
```

---

## Cross-Cutting Concerns

### Exception Handling

`LSCore.Exceptions` defines a hierarchy of exception types that map to HTTP status codes. The `LSCore.Exceptions.DependencyInjection` package provides middleware that catches these exceptions and translates them to HTTP responses automatically; any other exception becomes a 500. This is used across the modules -- Auth, Repository, ApiClient, SortAndPage and Validation all throw LSCore exception types.

### Dependency Injection Scanner

`LSCore.DependencyInjection` provides assembly scanning at startup (`builder.AddLSCoreDependencyInjection("MyProject")` on `IHostApplicationBuilder`, scanning the calling assembly plus every `*.dll` in the application base directory whose assembly name starts with the given root) with three convention sets, each of which can be switched off through `LSCoreDependencyInjectionOptions`. Only non-abstract, non-generic classes are considered:

1. **Default conventions**: `MyService : IMyService` (an implemented interface named `I` + the class name) registered as transient.
2. **Mapper conventions**: classes implementing `ILSCoreMapper<,>` registered as singleton.
3. **Validator conventions**: classes extending `LSCoreValidatorBase<T>` registered as singleton, with their `LSCoreValidatorBase<T>` base type as the service type (an ordinary registration, not a keyed service).

`app.UseLSCoreDependencyInjection()` then sets the static `Container.ServiceProvider`, which enables extension-method-based APIs (e.g., `entity.ToMapped<,>()`, `request.Validate()`) where constructor injection is not available.

### Logging

`LSCore.Logging` provides an `AddLSCoreLogging()` extension on `WebApplicationBuilder` that adds the console and debug log providers and returns the `ILoggingBuilder`.

### Common Utilities

- `LSCore.Common.Contracts`: Shared data types (e.g., `LSCoreIdRequest`).
- `LSCore.Common.Extensions`: Utility extension methods (e.g., enum extensions, default value helpers).

---

## NuGet Package Organization

All packages share a synchronized version number (currently **10.0.0**; the next release is developed on `advance/10.0.1`) and target **.NET 10.0** (`net10.0`). Each publishable package includes:

- `RepositoryUrl` pointing to `https://github.com/LimitlessSoft/LSCore`
- A `LICENSE` file (`PackageLicenseFile`)
- A `README.md` file (`PackageReadmeFile`)
- NuGet packaging metadata, including a `<Description>` (which is what marks a project as publishable)

The CI/CD pipeline publishes all packages in parallel (one job per package) to nuget.org on every push to `main`, or on a manual `workflow_dispatch`. See `.github/workflows/pack-and-publish-nuget.yml` and [Build and Release](Build-and-Release.md).

The public surface of every package is snapshotted in
`tests/LSCore.Architecture.Tests/ApprovedApi/<Package>.verified.txt`. An intentional API change
means copying the failing test's `.received.txt` over the matching `.verified.txt` in the same PR,
so the change is reviewable in the diff; an unintentional one is a breaking change to a published
package.

### Published Packages (28 total)

| Module | Packages |
|---|---|
| ApiClient | `LSCore.ApiClient.Rest`, `LSCore.ApiClient.Rest.DependencyInjection` |
| Auth | `LSCore.Auth.Contracts` |
| Auth.Key | `LSCore.Auth.Key.Contracts`, `LSCore.Auth.Key.DependencyInjection` |
| Auth.UserPass | `LSCore.Auth.UserPass.Contracts`, `LSCore.Auth.UserPass.Domain`, `LSCore.Auth.UserPass.DependencyInjection` |
| Auth.Role | `LSCore.Auth.Role.Contracts`, `LSCore.Auth.Role.Domain`, `LSCore.Auth.Role.DependencyInjection` |
| Auth.Permission | `LSCore.Auth.Permission.Contracts`, `LSCore.Auth.Permission.Domain`, `LSCore.Auth.Permission.DependencyInjection` |
| Common | `LSCore.Common.Contracts`, `LSCore.Common.Extensions` |
| DependencyInjection | `LSCore.DependencyInjection` |
| Exceptions | `LSCore.Exceptions`, `LSCore.Exceptions.DependencyInjection` |
| Logging | `LSCore.Logging` |
| Mapper | `LSCore.Mapper.Contracts`, `LSCore.Mapper.Domain` |
| Repository | `LSCore.Repository.Contracts`, `LSCore.Repository` |
| SortAndPage | `LSCore.SortAndPage.Contracts`, `LSCore.SortAndPage.Domain` |
| Validation | `LSCore.Validation.Contracts`, `LSCore.Validation.Domain` |

---

## Design Principles and Patterns

### 1. Interface Segregation and Minimal Dependencies

Each package exposes only what is needed. Consumers install only the specific module they require, avoiding unnecessary transitive dependencies.

### 2. Convention over Configuration

The DI scanner automatically registers services based on naming conventions (interface matching, mapper interface detection, validator base class detection). No explicit registration calls are needed for most services.

### 3. Composition Root Pattern

DependencyInjection packages provide `Add*()` methods for service registration and `Use*()` methods for middleware configuration, following ASP.NET Core conventions. All wiring happens in `Program.cs`.

### 4. Repository Pattern with Soft Delete

`LSCore.Repository` provides a generic repository base class with built-in soft-delete support (`IsActive` flag), audit fields (`CreatedAt`, `UpdatedAt`, `CreatedBy`, `UpdatedBy`), and standard CRUD operations backed by Entity Framework Core.

### 5. Middleware Pipeline Pattern

Auth modules and exception handling integrate via ASP.NET Core middleware. Each provides its own `*Middleware` class in its DependencyInjection package, registered through extension methods. (`LSCore.Logging` is not middleware; it only adds log providers.)

### 6. Generic Type Parameters for Extensibility

Auth modules use generic type parameters (e.g., `TEntityIdentifier`) to remain agnostic of the consumer's entity types. Consumers provide their own entity types and implementations at registration time.

### 7. Extension Method APIs

Where constructor injection is impractical (e.g., calling `entity.ToMapped<,>()` on any object), LSCore uses extension methods backed by the static service locator in `Container.ServiceProvider`.

### 8. Synchronized Versioning

All packages share the same version number. The `tools/version-upgrade` Node.js utility rewrites `<Version>` in every `.csproj` under the `src/LSCore.*` directories (sample apps are skipped; `LSCore.Build` is included) and commits the change through `version-upgrade.sh`; an architecture test fails if any publishable project drifts from the shared version.
