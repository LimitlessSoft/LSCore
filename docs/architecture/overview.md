# Architecture Overview

How LSCore is put together and why: the high-level shape, the Contracts / Domain /
DependencyInjection layering and its exemptions, the authoritative dependency graph between the
28 packages and their external references, and the design that cuts across modules. For *where*
each project lives, see [Project Structure](project-structure.md).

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

Read each arrow as "depends on". The per-project graph is in
[Module Dependency Graph](#module-dependency-graph).

---

## Layering: Contracts / Domain / DependencyInjection

LSCore modules decompose into up to three layers. Not every module has all three, but the
rules are uniform wherever a layer exists.

| Layer | Project name | Purpose | What lives here |
|---|---|---|---|
| **Contracts** | `LSCore.{Module}.Contracts` | Interfaces and data models, no implementation logic. | Interfaces (e.g. `ILSCoreMapper<TSource, TDestination>`), request/response DTOs, configuration classes, attributes, constants. |
| **Domain** | `LSCore.{Module}.Domain` | Implementation of the contracts. | Concrete classes implementing contract interfaces, extension methods, helpers. |
| **DependencyInjection** | `LSCore.{Module}.DependencyInjection` | ASP.NET Core integration glue. | `Extensions` classes with `Add*()` / `Use*()` methods, middleware classes. |

### Dependency Rules

```
DependencyInjection -----> Contracts + Domain   (wires them together)
Domain ------------------> Contracts            (implements the interfaces)
Contracts ---------------> external packages and shared foundations only
                           (LSCore.Auth.Contracts, LSCore.Exceptions)
```

**Contracts never depend on Domain or DependencyInjection, and Domain never depends on
DependencyInjection.** A consumer can therefore reference only a Contracts package to code
against interfaces and pull in Domain and DependencyInjection at the composition root.

`tests/LSCore.Architecture.Tests` enforces both rules, together with an acyclic project graph and
no references to sample apps, so a violation fails CI (see
[Testing](../contributing/testing.md)).

### Exemptions and Variations

The shared `LSCore.DependencyInjection` package is not a feature's DI layer and is exempt from
the "Domain never depends on DependencyInjection" rule: `LSCore.Mapper.Domain` and
`LSCore.Validation.Domain` depend on it.

| Shape | Modules | Why |
|---|---|---|
| Contracts + Domain + DI | Auth.UserPass, Auth.Role, Auth.Permission | Full pattern. `LSCore.Auth.UserPass.DependencyInjection` deliberately references Contracts but **not** Domain -- the consumer supplies the manager type. |
| Contracts + Domain (no DI) | Mapper, SortAndPage, Validation | Mapper and Validation register through the central `LSCore.DependencyInjection` scanner; SortAndPage needs no registration (plain extension methods on `IQueryable<T>`). |
| Contracts + DI (no Domain) | Auth.Key | |
| Contracts + implementation (not suffixed `.Domain`) | Repository | `LSCore.Repository.Contracts` and `LSCore.Repository`. |
| Implementation + DI (no Contracts) | Exceptions, ApiClient.Rest | `LSCore.Exceptions` holds the exception classes directly, with the middleware in `LSCore.Exceptions.DependencyInjection`; `LSCore.ApiClient.Rest` likewise with `LSCore.ApiClient.Rest.DependencyInjection`. |
| Single project | Logging, DependencyInjection | Foundational and small enough not to need decomposition. |
| Split by kind, not layer | Common | `LSCore.Common.Contracts` and `LSCore.Common.Extensions`, two small dependency-free packages. |

Example of the full pattern, Auth.Permission:

```
LSCore.Auth.Permission.Contracts     <-- interfaces, attributes
    |
    +<--- LSCore.Auth.Permission.Domain      <-- LSCoreAuthPermissionManager
    |
    +<--- LSCore.Auth.Permission.DependencyInjection  <-- middleware, Extensions.cs
              (also depends on Domain)
```

Each Auth sub-module is an independently published package, so consumers install only the auth
strategies they need.

---

## Module Dependency Graph

This is the single authoritative project-to-project graph; other pages link here rather than
listing dependencies. Each arrow reads "depends on":

```
LSCore.ApiClient.Rest.DI -----> LSCore.ApiClient.Rest
LSCore.ApiClient.Rest ---------> LSCore.Auth.Key.Contracts
                                 LSCore.Exceptions

LSCore.Auth.Key.DI ------------> LSCore.Auth.Key.Contracts
LSCore.Auth.Key.Contracts -----> LSCore.Auth.Contracts
                                 LSCore.Exceptions

LSCore.Auth.UserPass.DI -------> LSCore.Auth.UserPass.Contracts   (not Domain)
LSCore.Auth.UserPass.Domain ---> LSCore.Auth.UserPass.Contracts
LSCore.Auth.UserPass.Contracts > LSCore.Auth.Contracts
                                 LSCore.Exceptions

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

LSCore.SortAndPage.Domain -----> LSCore.SortAndPage.Contracts
                                 LSCore.Exceptions
LSCore.SortAndPage.Contracts --> LSCore.Exceptions

LSCore.Validation.Domain ------> LSCore.Validation.Contracts
                                 LSCore.DependencyInjection
                                 LSCore.Exceptions

LSCore.Repository -------------> LSCore.Repository.Contracts
                                 LSCore.Exceptions

No LSCore dependencies:
  LSCore.Auth.Contracts, LSCore.Exceptions, LSCore.DependencyInjection, LSCore.Logging,
  LSCore.Mapper.Contracts, LSCore.Validation.Contracts, LSCore.Repository.Contracts,
  LSCore.Common.Contracts, LSCore.Common.Extensions
```

(`.DI` abbreviates `.DependencyInjection`.) In summary, the shared foundations are:

- `LSCore.Exceptions` -- used by Repository, the four `Auth.*.Contracts`, ApiClient.Rest,
  SortAndPage.Contracts/.Domain, Validation.Domain and Exceptions.DependencyInjection.
- `LSCore.Auth.Contracts` -- used by the four `Auth.*.Contracts`, and so by every Auth sub-module.
- `LSCore.DependencyInjection` -- used by Mapper.Domain and Validation.Domain.

`LSCore.Build` (not shipped) references 24 of the 28 packages directly; see
[Packaging and CI](../releasing/packaging-and-ci.md).

### External References

NuGet packages:

| Package | Version track | Used by |
|---|---|---|
| `Microsoft.AspNetCore.Authentication.JwtBearer` | 10.0.x | LSCore.Auth.UserPass.DependencyInjection |
| `BCrypt.Net-Next` | 4.x | LSCore.Auth.UserPass.Domain |
| `Microsoft.Extensions.Logging.Abstractions` | 10.0.x | LSCore.Auth.UserPass.Domain |
| `System.IdentityModel.Tokens.Jwt` | 8.x | LSCore.Auth.UserPass.Domain |
| `Microsoft.IdentityModel.Tokens` | 8.x | LSCore.Auth.UserPass.Contracts |
| `Microsoft.EntityFrameworkCore` | 10.0.x | LSCore.Repository.Contracts |
| `Microsoft.Extensions.Configuration.Abstractions` | 10.0.x | LSCore.Repository.Contracts |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | 10.0.x | LSCore.DependencyInjection |
| `Microsoft.Extensions.Hosting.Abstractions` | 10.0.x | LSCore.DependencyInjection |
| `FluentValidation` | 12.x | LSCore.Validation.Domain |
| `Newtonsoft.Json` | 13.x | LSCore.Validation.Domain |

The authoritative list, with exact versions, is `expectedDependencies` in
[`DependencyContractTests.cs`](../../tests/LSCore.Architecture.Tests/DependencyContractTests.cs),
which fails when a csproj and the table disagree -- so a new or bumped dependency is updated
there in the same PR. `Microsoft.Extensions.*` and `Microsoft.EntityFrameworkCore` must stay on
the target framework's major; `Microsoft.IdentityModel.*` is on its own 8.x track.

Framework reference `Microsoft.AspNetCore.App` is carried by `LSCore.Auth.Contracts`,
`LSCore.Logging`, and every `*.DependencyInjection` package except `LSCore.DependencyInjection`
itself (the four Auth DI packages, Exceptions DI, ApiClient.Rest DI). `LSCore.Auth.Contracts`
used to pin the legacy `Microsoft.AspNetCore.Authentication` 2.3.0 package, which dragged
transitive advisories into every consumer; it was replaced by the shared framework in 10.0.0.

---

## Cross-Cutting Design

### Exception Handling

`LSCore.Exceptions` defines exception types that map to HTTP status codes, and
`LSCore.Exceptions.DependencyInjection` provides the middleware that translates them into
responses; any other exception becomes a 500. Auth, Repository, ApiClient, SortAndPage and
Validation all throw LSCore exception types, so a consumer gets consistent status codes by adding
one middleware. The type-to-status mapping, logging behaviour and response format are in
[Exceptions](../modules/exceptions.md).

### Dependency Injection Scanner and Service Locator

`LSCore.DependencyInjection` scans assemblies at startup and registers services by convention
(interface matching, mappers, validators), so most services need no explicit registration call.
`UseLSCoreDependencyInjection()` then sets the static `Container.ServiceProvider`, which backs the
extension-method APIs (`ToMapped<,>()`, `Validate()`) where constructor injection is not
available. Scanning rules, lifetimes and options are in
[Dependency Injection](../modules/dependency-injection.md).

### Logging

`LSCore.Logging` only adds the console and debug log providers through `AddLSCoreLogging()`; it
is not middleware. See [Common and Logging](../modules/common-and-logging.md).

---

## Design Principles

1. **Minimal dependencies.** Each package exposes only what its layer needs, and consumers
   install only the modules they use, avoiding unnecessary transitive dependencies. The
   [External References](#external-references) table is pinned by a test for this reason.
2. **Convention over configuration.** The DI scanner registers services by naming and type
   conventions instead of explicit registration calls.
3. **Composition root.** DependencyInjection packages expose `Add*()` methods for service
   registration and `Use*()` methods for middleware, following ASP.NET Core conventions; all
   wiring happens in the consumer's `Program.cs`.
4. **Middleware pipeline.** Auth modules and exception handling integrate as ASP.NET Core
   middleware, each with its own `*Middleware` class in its DependencyInjection package.
5. **Generic type parameters.** Auth modules take generic parameters (e.g. `TEntityIdentifier`)
   so they stay agnostic of the consumer's entity and identifier types.
6. **Extension-method APIs over a service locator.** Where constructor injection is impractical
   (e.g. `entity.ToMapped<,>()` on any object), LSCore uses extension methods backed by
   `Container.ServiceProvider`.
7. **Approved public API.** The public surface of every package is snapshotted in
   `tests/LSCore.Architecture.Tests/ApprovedApi/<Package>.verified.txt`; an unintentional change
   is a breaking change to a published package. See [Testing](../contributing/testing.md).
8. **Synchronized versioning.** All 28 packages share one version number and target `net10.0`;
   an architecture test fails if any publishable project drifts. See
   [Versioning](../releasing/versioning.md).
