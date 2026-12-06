# LSCore Project Structure

This document provides a detailed map of the repository layout, each project's purpose, inter-project dependencies, naming conventions, and file organization patterns.

---

## Directory Layout

```
LSCore/
|-- .claude/
|   |-- agents/                           # Subagent definitions (techwriter)
|   +-- skills/                           # Executable procedures: commit, open-pr, release, worktree
|
|-- .github/
|   +-- workflows/
|       |-- build-and-test.yml            # PRs and pushes to main/advance/**: build, test + coverage, format, vulnerable packages
|       |-- mutation-testing.yml          # Nightly/manual mutation testing
|       +-- pack-and-publish-nuget.yml    # Push to main: pack and publish all 28 NuGet packages
|
|-- docs/                                 # Internal/contributor documentation (these pages)
|
|-- src/
|   |-- LSCore.ApiClient/                 # REST API client module
|   |   |-- LSCore.ApiClient.Rest/
|   |   +-- LSCore.ApiClient.Rest.DependencyInjection/
|   |
|   |-- LSCore.Auth/                      # Authentication and authorization modules
|   |   |-- LSCore.Auth.Contracts/        # Shared auth contracts
|   |   |-- LSCore.Auth.Key.Contracts/
|   |   |-- LSCore.Auth.Key.DependencyInjection/
|   |   |-- LSCore.Auth.Permission.Contracts/
|   |   |-- LSCore.Auth.Permission.Domain/
|   |   |-- LSCore.Auth.Permission.DependencyInjection/
|   |   |-- LSCore.Auth.Role.Contracts/
|   |   |-- LSCore.Auth.Role.Domain/
|   |   |-- LSCore.Auth.Role.DependencyInjection/
|   |   |-- LSCore.Auth.UserPass.Contracts/
|   |   |-- LSCore.Auth.UserPass.Domain/
|   |   +-- LSCore.Auth.UserPass.DependencyInjection/
|   |
|   |-- LSCore.Build/                     # Aggregator project for build verification
|   |   |-- LSCore.Build.csproj
|   |   +-- README.md
|   |
|   |-- LSCore.Common/                    # Shared utilities
|   |   |-- LSCore.Common.Contracts/
|   |   +-- LSCore.Common.Extensions/
|   |
|   |-- LSCore.DependencyInjection/       # Convention-based DI scanner
|   |
|   |-- LSCore.Exceptions/               # Exception types and middleware
|   |   |-- LSCore.Exceptions/
|   |   +-- LSCore.Exceptions.DependencyInjection/
|   |
|   |-- LSCore.Logging/                  # Logging configuration
|   |
|   |-- LSCore.Mapper/                   # Object mapping
|   |   |-- LSCore.Mapper.Contracts/
|   |   +-- LSCore.Mapper.Domain/
|   |
|   |-- LSCore.Repository/               # Generic repository with EF Core
|   |   |-- LSCore.Repository.Contracts/
|   |   +-- LSCore.Repository/
|   |
|   |-- LSCore.SortAndPage/              # Sorting and pagination
|   |   |-- LSCore.SortAndPage.Contracts/
|   |   +-- LSCore.SortAndPage.Domain/
|   |
|   |-- LSCore.Validation/               # Request validation (FluentValidation)
|   |   |-- LSCore.Validation.Contracts/
|   |   +-- LSCore.Validation.Domain/
|   |
|   |-- LICENSE                           # Packed into every NuGet package
|   |-- README.md                         # Packed into every NuGet package
|   |
|   +-- SampleApps/                       # Example applications (not packable)
|       |-- ApiClient/                    # Sample.ApiClient.Api, Sample.ApiClient.Backend.Api
|       |-- AuthCombined/                 # Sample.AuthCombined.Api
|       |-- AuthKey/                      # Sample.AuthKey.Api, Sample.AuthKeyProvider.Api
|       |-- AuthPassword/                 # Sample.AuthUserPass.Api
|       |-- AuthPermission/               # Sample.AuthPermission.Api
|       |-- AuthRole/                     # Sample.AuthRole.Api
|       |-- Mapper/                       # Sample.Mapper.Api
|       |-- SortAndPage/                  # Sample.SortAndPage.Api
|       |-- Validation/                   # Sample.Validation.Api
|       +-- Sample.ValidationWithRepository.Api/   # the project itself, no wrapper folder
|
|-- tests/
|   |-- Directory.Build.props             # Shared test settings (net10.0, xUnit v3/MTP, not packable)
|   |-- TestHostSettings.cs               # Linked into every test project
|   |-- LSCore.{Module}.Tests/            # One per shipped module (13 projects)
|   |-- LSCore.Architecture.Tests/        # Public API approval, packaging, layering rules
|   |   +-- ApprovedApi/                  # *.verified.txt public-surface snapshot per package
|   |-- LSCore.IntegrationTests/          # Middleware ordering, end-to-end over the sample apps
|   |-- LSCore.PropertyTests/             # Property-based, concurrency and stress tests
|   |-- LSCore.TestKit/                   # Shared fixtures (not a test project)
|   |-- LSCore.Benchmarks/                # BenchmarkDotNet baselines (not a test project)
|   |-- mutation/                         # run-mutation-tests.py and the mutants.json catalogue
|   +-- README.md
|
|-- tools/
|   +-- version-upgrade/                  # Node.js tool for synchronized version bumps
|       |-- package.json
|       |-- package-lock.json
|       |-- version-upgrade.config
|       |-- version-upgrade.js
|       +-- version-upgrade.sh
|
|-- .csharpierrc                          # CSharpier code formatter configuration
|-- .csharpierignore                      # Keeps csproj/props/targets/config out of CSharpier
|-- .dockerignore                         # Docker build context filter for the sample apps
|-- CLAUDE.md                             # Agent/contributor ground rules
|-- global.json                           # Opts dotnet test into Microsoft.Testing.Platform
|-- stryker-config.json                   # Stryker.NET config (advisory; mirrors tests/mutation)
|-- LSCore.sln                            # Visual Studio solution file
|-- LSCore.sln.DotSettings               # ReSharper/Rider settings (LS abbreviation)
+-- README.md
```

---

## Project Descriptions

### Core Infrastructure

| Project | Purpose |
|---|---|
| **LSCore.DependencyInjection** | Convention-based assembly scanner (`AddLSCoreDependencyInjection()` on `IHostApplicationBuilder`, `UseLSCoreDependencyInjection()` on `IHost`) that auto-registers services (transient for interface matching, singleton for mappers and validators). Provides `Container.ServiceProvider` static locator. Depends on `Microsoft.Extensions.DependencyInjection.Abstractions` and `Microsoft.Extensions.Hosting.Abstractions`. |
| **LSCore.Exceptions** | Exception type hierarchy mapping to HTTP status codes: `LSCoreBadRequestException` (400), `LSCoreUnauthenticatedException` (401), `LSCoreForbiddenException` (403), `LSCoreNotFoundException` (404), `LSCoreInternalException` (500). No external dependencies. |
| **LSCore.Exceptions.DependencyInjection** | ASP.NET Core middleware (`LSCoreExceptionsHandleMiddleware`, enabled with `UseLSCoreExceptionsHandler()` on `WebApplication`) that catches exceptions and maps LSCore exceptions to HTTP status codes (anything else becomes 500). Depends on `LSCore.Exceptions`; references `Microsoft.AspNetCore.App`. |
| **LSCore.Logging** | Extension method `AddLSCoreLogging()` that adds console and debug log providers on `WebApplicationBuilder`. References `Microsoft.AspNetCore.App`. |
| **LSCore.Build** | Aggregator project that builds the publishable LSCore packages: it references 24 of the 28 directly, reaches `LSCore.Auth.Contracts` and `LSCore.Auth.Key.Contracts` transitively, and misses `LSCore.Common.*` (a known gap pinned by `PackagingMetadataTests` -- see [Build and Release](Build-and-Release.md#lscorebuild-project)). Used to verify that they compile together. Not published to NuGet (no `<Description>`). Sets `<Configuration>Release</Configuration>`. |

### Common Utilities

| Project | Purpose |
|---|---|
| **LSCore.Common.Contracts** | Shared data types such as `LSCoreIdRequest`. No dependencies. |
| **LSCore.Common.Extensions** | Utility extension methods: `DefaultValueType`, `EnumExtensions`. No dependencies. |

### Authentication and Authorization

| Project | Purpose |
|---|---|
| **LSCore.Auth.Contracts** | Shared auth contracts: `ILSCoreAuthEntity`, `LSCoreAuthAttribute`, `LSCoreAuthConfiguration`, `LSCoreAuthContextEntity`, `LSCoreAuthEntityType`, `LSCoreJwt`, and the `LSCoreAuthClaims` / `LSCoreAuthTokenTypes` constants (namespace `LSCore.Auth.Contracts.Constants`). References the `Microsoft.AspNetCore.App` shared framework. |
| **LSCore.Auth.Key.Contracts** | API-key auth interfaces: `ILSCoreAuthKeyProvider`, `LSCoreAuthKeyConfiguration`, `LSCoreAuthKeyHeaders`. Depends on `LSCore.Auth.Contracts` and `LSCore.Exceptions`. |
| **LSCore.Auth.Key.DependencyInjection** | Middleware and DI wiring for API-key authentication: `LSCoreAuthKeyMiddleware`, `Extensions.AddLSCoreAuthKey()` / `UseLSCoreAuthKey()`, and an internal `DummyLSCoreAuthKeyProvider` used by the provider-less `AddLSCoreAuthKey` overload. Depends on `LSCore.Auth.Key.Contracts`; references `Microsoft.AspNetCore.App`. |
| **LSCore.Auth.UserPass.Contracts** | Username/password auth interfaces: `ILSCoreAuthUserPassEntity<TEntityIdentifier>`, `ILSCoreAuthUserPassManager<TEntityIdentifier>`, `ILSCoreAuthUserPassIdentityEntityRepository<TEntityIdentifier>`, `LSCoreAuthUserPassConfiguration`, `LSCoreAuthUserPassTokenValidation` (the `TokenValidationParameters` shared by the bearer handler and the refresh flow). Depends on `LSCore.Auth.Contracts`, `LSCore.Exceptions` and `Microsoft.IdentityModel.Tokens`. |
| **LSCore.Auth.UserPass.Domain** | JWT-based username/password authentication using BCrypt password hashing. `LSCoreAuthUserPassManager<T>` implements `ILSCoreAuthUserPassManager<T>`; `LSCoreAuthUserPassHelpers.HashPassword()` is public. Depends on `LSCore.Auth.UserPass.Contracts`, `BCrypt.Net-Next`, `Microsoft.Extensions.Logging.Abstractions` and `System.IdentityModel.Tokens.Jwt`. |
| **LSCore.Auth.UserPass.DependencyInjection** | DI wiring and middleware for UserPass auth: `LSCoreAuthUserPassMiddleware`, `Extensions.AddLSCoreAuthUserPass<>()` / `UseLSCoreAuthUserPass<>()`. Configures JWT Bearer authentication. Depends on `LSCore.Auth.UserPass.Contracts` (not Domain -- the consumer supplies the manager type) and `Microsoft.AspNetCore.Authentication.JwtBearer`. |
| **LSCore.Auth.Role.Contracts** | Role-based auth interfaces: `ILSCoreAuthRoleEntity`, `ILSCoreAuthRoleIdentityEntityRepository`, `ILSCoreAuthRoleManager`, `LSCoreAuthRoleAttribute<TRole>`. Depends on `LSCore.Auth.Contracts` and `LSCore.Exceptions`. |
| **LSCore.Auth.Role.Domain** | `LSCoreAuthRoleManager<TAuthEntityIdentifier, TRole>`, the implementation of `ILSCoreAuthRoleManager`. Depends on Contracts. |
| **LSCore.Auth.Role.DependencyInjection** | Middleware and DI wiring for role-based authorization: `LSCoreAuthRoleMiddleware`, `Extensions.AddLSCoreAuthRole<>()` / `UseLSCoreAuthRole<>()`. Depends on Contracts and Domain; references `Microsoft.AspNetCore.App`. |
| **LSCore.Auth.Permission.Contracts** | Permission-based auth interfaces: `ILSCoreAuthPermissionEntity`, `ILSCoreAuthPermissionIdentityEntityRepository`, `ILSCoreAuthPermissionManager`, `LSCoreAuthPermissionAttribute<TPermission>`. Depends on `LSCore.Auth.Contracts` and `LSCore.Exceptions`. |
| **LSCore.Auth.Permission.Domain** | `LSCoreAuthPermissionManager<TAuthEntityIdentifier, TPermission>`, the implementation of `ILSCoreAuthPermissionManager`. Depends on Contracts. |
| **LSCore.Auth.Permission.DependencyInjection** | Middleware and DI wiring for permission-based authorization: `LSCoreAuthPermissionMiddleware`, `Extensions.AddLSCoreAuthPermission<>()` / `UseLSCoreAuthPermission<>()`. Depends on Contracts and Domain; references `Microsoft.AspNetCore.App`. |

### Data Access

| Project | Purpose |
|---|---|
| **LSCore.Repository.Contracts** | Repository interfaces and base entity types: `ILSCoreRepositoryBase<TEntity>`, `ILSCoreDbContext`, `ILSCoreEntity`, `ILSCoreEntityBase`, `ILSCoreEntityMap`, `ILSCoreCurrentUserProvider`, `LSCoreEntity` (base class with `Id`, `IsActive`, `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy`). Depends on `Microsoft.EntityFrameworkCore` and `Microsoft.Extensions.Configuration.Abstractions` (10.0.x). |
| **LSCore.Repository** | Generic repository implementation: `LSCoreRepositoryBase<TEntity>` with CRUD, soft-delete, and hard-delete. `LSCoreDbContext<TContext>`, `LSCoreEntityMap<TEntity>`, `LSCoreExtensions.AddMap<>()` (on `EntityTypeBuilder<TEntity>`). Depends on `LSCore.Repository.Contracts` and `LSCore.Exceptions`. |

### Object Mapping

| Project | Purpose |
|---|---|
| **LSCore.Mapper.Contracts** | Mapper interface: `ILSCoreMapper<TSource, TDestination>` with `ToMapped()` method. No dependencies. |
| **LSCore.Mapper.Domain** | Extension methods `ToMapped<TSource, TDestination>()` and `ToMappedList<>()` that resolve mapper implementations via the DI container. Depends on `LSCore.Mapper.Contracts` and `LSCore.DependencyInjection`. |

### Validation

| Project | Purpose |
|---|---|
| **LSCore.Validation.Contracts** | Validator interface `ILSCoreValidator<TRequest>`, `LSCoreValidationMessageAttribute`, and `Extensions.GetValidationMessage()` for validation messages from enums. No dependencies. |
| **LSCore.Validation.Domain** | `LSCoreValidatorBase<TRequest>` (extends FluentValidation's `AbstractValidator<T>`), and the `Validate<T>()` extension method that resolves validators via DI and throws `LSCoreBadRequestException` on failure. Depends on FluentValidation, Newtonsoft.Json, `LSCore.DependencyInjection` and `LSCore.Exceptions`. |

### Sorting and Pagination

| Project | Purpose |
|---|---|
| **LSCore.SortAndPage.Contracts** | Request/response models: `LSCoreSortableRequest<TSortColumn>`, `LSCoreSortableAndPageableRequest<TSortColumn>`, `LSCoreSortedAndPagedResponse<T>`, `LSCoreSortRule<T>`, `LSCorePaginationData`. `QueryableExtensions` (`SortQuery`, `SortAndPageQuery`) on `IQueryable<T>`. Depends on `LSCore.Exceptions`. |
| **LSCore.SortAndPage.Domain** | `ToSortedAndPagedResponse<>()` extension methods on `IQueryable<T>` that apply sorting, pagination, and optional mapping. Depends on Contracts and `LSCore.Exceptions`. |

### REST API Client

| Project | Purpose |
|---|---|
| **LSCore.ApiClient.Rest** | Abstract `LSCoreApiClient` base class for making HTTP calls to microservices, with built-in API-key header support and status-code-to-exception mapping; `LSCoreApiClientRestConfiguration<TClient>` / `ILSCoreApiClientRestConfiguration`; `HttpClientExtensions.GetAsJsonAsync()`. Depends on `LSCore.Auth.Key.Contracts` and `LSCore.Exceptions`. |
| **LSCore.ApiClient.Rest.DependencyInjection** | DI wiring for the REST API client: `WebApplicationBuilderExtensions.AddLSCoreApiClientRest<TClient>()` (no `Use*` method). Depends on `LSCore.ApiClient.Rest`; references `Microsoft.AspNetCore.App`. |

### Sample Applications

| Project | Demonstrates |
|---|---|
| **Sample.ApiClient.Api** | Calling another service through `LSCoreApiClient` |
| **Sample.ApiClient.Backend.Api** | The backend service `Sample.ApiClient.Api` calls |
| **Sample.AuthKey.Api** | API-key authentication |
| **Sample.AuthKeyProvider.Api** | API-key provider implementation |
| **Sample.AuthUserPass.Api** | Username/password JWT authentication |
| **Sample.AuthRole.Api** | Role-based authorization |
| **Sample.AuthPermission.Api** | Permission-based authorization |
| **Sample.AuthCombined.Api** | Combining Key + UserPass authentication (also references the `Sample.AuthKey.Api` project) |
| **Sample.Mapper.Api** | Object mapping with `ILSCoreMapper` |
| **Sample.Validation.Api** | Request validation with `LSCoreValidatorBase` |
| **Sample.ValidationWithRepository.Api** | Validators that consult a repository. The repository is the sample's own `UserRepository`, not `LSCore.Repository` -- no sample app references `LSCore.Repository` |
| **Sample.SortAndPage.Api** | Sorting and pagination |

Every sample app has a `Dockerfile` whose base image tracks the target framework (checked by the architecture tests). No sample app is packable.

### Tests

| Project | Covers |
|---|---|
| **LSCore.{Module}.Tests** | One per shipped module: `ApiClient.Rest`, `Auth.Key`, `Auth.Permission`, `Auth.Role`, `Auth.UserPass`, `Common`, `DependencyInjection`, `Exceptions`, `Logging`, `Mapper`, `Repository`, `SortAndPage`, `Validation` |
| **LSCore.Architecture.Tests** | Public API approval (`ApprovedApi/*.verified.txt`, one per published package), packaging metadata, publish-workflow and `LSCore.Build` coverage, layering and dependency rules, single version and target framework |
| **LSCore.IntegrationTests** | Middleware ordering and end-to-end flows over the sample apps |
| **LSCore.PropertyTests** | Property-based, concurrency and stress tests |
| **LSCore.TestKit** | Shared fixtures. Not a test project. |
| **LSCore.Benchmarks** | BenchmarkDotNet baselines. Not a test project, not a CI gate. |

Nothing under `tests/` is packable or referenced from `LSCore.Build`. See `tests/README.md`.

---

## Project Dependency Map

### Core Dependencies (what most modules depend on)

```
LSCore.Exceptions       -- used by Repository, the four Auth.*.Contracts, ApiClient.Rest,
                           SortAndPage.Contracts/.Domain, Validation.Domain, Exceptions.DI
LSCore.Auth.Contracts   -- used by the four Auth.*.Contracts (and so by all Auth.* sub-modules)
LSCore.DependencyInjection -- used by Mapper.Domain, Validation.Domain
```

### Module-Internal Dependencies

Each module that follows the three-layer pattern has this internal structure:

```
*.DependencyInjection --> *.Contracts
                      --> *.Domain (if exists; Auth.UserPass.DI deliberately does not)

*.Domain              --> *.Contracts

*.Contracts           --> (external/shared only)
```

### External NuGet Dependencies

| Package | Used By |
|---|---|
| `Microsoft.AspNetCore.Authentication.JwtBearer` (10.0.11) | LSCore.Auth.UserPass.DependencyInjection |
| `BCrypt.Net-Next` (4.0.3) | LSCore.Auth.UserPass.Domain |
| `Microsoft.Extensions.Logging.Abstractions` (10.0.11) | LSCore.Auth.UserPass.Domain |
| `System.IdentityModel.Tokens.Jwt` (8.22.0) | LSCore.Auth.UserPass.Domain |
| `Microsoft.IdentityModel.Tokens` (8.22.0) | LSCore.Auth.UserPass.Contracts |
| `Microsoft.EntityFrameworkCore` (10.0.11) | LSCore.Repository.Contracts |
| `Microsoft.Extensions.Configuration.Abstractions` (10.0.11) | LSCore.Repository.Contracts |
| `Microsoft.Extensions.DependencyInjection.Abstractions` (10.0.11) | LSCore.DependencyInjection |
| `Microsoft.Extensions.Hosting.Abstractions` (10.0.11) | LSCore.DependencyInjection |
| `FluentValidation` (12.1.1) | LSCore.Validation.Domain |
| `Newtonsoft.Json` (13.0.4) | LSCore.Validation.Domain |

Versions change with dependency updates; the authoritative list is `expectedDependencies` in
`tests/LSCore.Architecture.Tests/DependencyContractTests.cs`, which fails when a csproj and the
table disagree. `Microsoft.Extensions.*` and `Microsoft.EntityFrameworkCore` must stay on the
target framework's major; `Microsoft.IdentityModel.*` is on its own 8.x track.

Framework references to `Microsoft.AspNetCore.App` are used by: Auth.Contracts, the Auth DI packages, Exceptions DI, Logging, ApiClient DI. (`LSCore.Auth.Contracts` used to pin the legacy `Microsoft.AspNetCore.Authentication` 2.3.0 package; that was replaced by the shared framework in 10.0.0.)

---

## Naming Conventions

### Project Naming

- **Root module**: `LSCore.{ModuleName}` (e.g., `LSCore.Logging`)
- **Contracts sub-project**: `LSCore.{ModuleName}.Contracts`
- **Domain sub-project**: `LSCore.{ModuleName}.Domain`
- **DI sub-project**: `LSCore.{ModuleName}.DependencyInjection`
- **Nested sub-modules**: `LSCore.{Module}.{SubModule}.{Layer}` (e.g., `LSCore.Auth.UserPass.Domain`)

### Namespace Naming

Namespaces follow project names (a sub-namespace such as `LSCore.Auth.Contracts.Constants` is
allowed, and is the only one in the public API today):

```csharp
namespace LSCore.Auth.UserPass.Domain;
namespace LSCore.Validation.Contracts;
namespace LSCore.DependencyInjection;
```

### Type Naming

- Interfaces: `ILSCore{Feature}` (e.g., `ILSCoreMapper`, `ILSCoreRepositoryBase`, `ILSCoreAuthKeyProvider`)
- Base classes: `LSCore{Feature}Base` (e.g., `LSCoreValidatorBase`, `LSCoreRepositoryBase`)
- Entity classes: `LSCore{Feature}` (e.g., `LSCoreEntity`, `LSCoreJwt`)
- Exceptions: `LSCore{HttpStatus}Exception` (e.g., `LSCoreBadRequestException`, `LSCoreNotFoundException`)
- Attributes: `LSCore{Feature}Attribute` (e.g., `LSCoreAuthAttribute`, `LSCoreValidationMessageAttribute`)
- Extension classes: `Extensions` (within the module namespace); exceptions are `HostApplicationBuilderExtensions` (DependencyInjection), `WebApplicationBuilderExtensions` (ApiClient.Rest.DependencyInjection), `HttpClientExtensions` (ApiClient.Rest), `LSCoreExtensions` (Repository), `QueryableExtensions` (SortAndPage.Contracts) and `EnumExtensions` (Common.Extensions)
- Configuration classes: `LSCore{Feature}Configuration` (e.g., `LSCoreAuthUserPassConfiguration`)
- Middleware: `LSCore{Feature}Middleware` (e.g., `LSCoreExceptionsHandleMiddleware`, `LSCoreAuthKeyMiddleware`)
- DI extension classes: usually `Extensions` (provides `Add*()` and `Use*()` methods)

### DI Extension Method Naming

- Registration: `AddLSCore{Feature}()` or `AddLSCore{Feature}<TGenericParams>()`
- Middleware activation: `UseLSCore{Feature}()` or `UseLSCore{Feature}<TGenericParams>()`

The architecture tests enforce that every public extension method on `WebApplicationBuilder`,
`IHostApplicationBuilder`, `WebApplication`, `IHost` or `ILoggingBuilder` is named `Add*`/`Use*`, that every DependencyInjection package exposes an `LSCore`-prefixed entry point, that
middleware classes are named `*Middleware` and live in the DependencyInjection layer, and that
public types sit under a namespace matching their assembly.

### Abbreviation Policy

The ReSharper/Rider settings (`LSCore.sln.DotSettings`) declare `LS` as an accepted abbreviation to avoid naming warnings.

---

## File Organization Patterns

### Contracts Projects

Contracts projects contain interface files, one per file, named after the interface:

```
LSCore.Auth.UserPass.Contracts/
    ILSCoreAuthUserPassEntity.cs
    ILSCoreAuthUserPassIdentityEntityRepository.cs
    ILSCoreAuthUserPassManager.cs
    LSCoreAuthUserPassConfiguration.cs
    LSCoreAuthUserPassTokenValidation.cs
```

### Domain Projects

Domain projects contain implementations and extension methods:

```
LSCore.Auth.UserPass.Domain/
    LSCoreAuthUserPassManager.cs       <-- implements interface
    LSCoreAuthUserPassHelpers.cs       <-- public static helpers (HashPassword)
```

### DependencyInjection Projects

DI projects follow a consistent pattern:

```
LSCore.Auth.UserPass.DependencyInjection/
    Extensions.cs                      <-- Add*() and Use*() methods
    LSCoreAuthUserPassMiddleware.cs     <-- ASP.NET Core middleware
```

### NuGet Packaging Files

Every publishable project's `.csproj` sets `RepositoryUrl`, `PackageLicenseFile`,
`PackageReadmeFile` and `<Description>`, and includes:

```xml
<None Include="..\..\LICENSE">
  <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
  <Pack>True</Pack>
  <PackagePath>\</PackagePath>
</None>
<Content Include="..\..\README.md">
  <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
  <Pack>True</Pack>
  <PackagePath>\</PackagePath>
</Content>
```

This ensures each NuGet package ships with the license and README. The paths resolve to
`src/LICENSE` and `src/README.md` (top-level projects such as `LSCore.Logging` use `..\LICENSE` /
`..\README.md`), not to the repository-root `README.md`.

---

## Solution Organization

The Visual Studio solution uses solution folders to group related projects:

| Solution Folder | Contains |
|---|---|
| `LSCore.Auth` | All auth sub-module projects; `LSCore.Auth.Contracts` sits directly in it |
| `LSCore.Auth.UserPass` | Nested under LSCore.Auth: UserPass Contracts/Domain/DI |
| `LSCore.Auth.Key` | Nested under LSCore.Auth: Key Contracts/DI |
| `LSCore.Auth.Role` | Nested under LSCore.Auth: Role Contracts/Domain/DI |
| `LSCore.Auth.Permission` | Nested under LSCore.Auth: Permission Contracts/Domain/DI |
| `LSCore.Validation` | Validation Contracts/Domain |
| `LSCore.Mapper` | Mapper Contracts/Domain |
| `LSCore.SortAndPage` | SortAndPage Contracts/Domain |
| `LSCore.Repository` | Repository Contracts/Implementation |
| `LSCore.ApiClient` | ApiClient Rest/DI |
| `LSCore.Exceptions` | Exceptions/DI |
| `LSCore.Common` | Common Contracts/Extensions |
| `SampleApps` | All sample applications, in sub-folders `ApiClient`, `AuthCombined`, `AuthKey`, `AuthPermission`, `AuthRole`, `AuthUserPass`, `Mapper`, `SortAndPage`, `Validation`, `ValidationWithRepository` (the solution folder `AuthUserPass` is `AuthPassword/` on disk, and `ValidationWithRepository` has no wrapper folder on disk) |
| `tests` | All test projects, `LSCore.TestKit` and `LSCore.Benchmarks` |

Top-level projects (not in solution folders): `LSCore.DependencyInjection`, `LSCore.Build`, `LSCore.Logging`.
