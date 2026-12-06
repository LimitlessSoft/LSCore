# Project Structure

Where everything lives: the repository layout, what each of the 28 published packages is for and
its entry points, the unpublished `LSCore.Build` aggregate, the sample apps, the test projects and
the solution folders. How the packages depend on each other is in the
[Module Dependency Graph](overview.md#module-dependency-graph).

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
|   |-- LSCore.Build/                     # Aggregator project for build verification (not published)
|   |
|   |-- LSCore.Common/                    # Shared utilities
|   |   |-- LSCore.Common.Contracts/
|   |   +-- LSCore.Common.Extensions/
|   |
|   |-- LSCore.DependencyInjection/       # Convention-based DI scanner
|   |
|   |-- LSCore.Exceptions/                # Exception types and middleware
|   |   |-- LSCore.Exceptions/
|   |   +-- LSCore.Exceptions.DependencyInjection/
|   |
|   |-- LSCore.Logging/                   # Logging configuration
|   |
|   |-- LSCore.Mapper/                    # Object mapping
|   |   |-- LSCore.Mapper.Contracts/
|   |   +-- LSCore.Mapper.Domain/
|   |
|   |-- LSCore.Repository/                # Generic repository with EF Core
|   |   |-- LSCore.Repository.Contracts/
|   |   +-- LSCore.Repository/
|   |
|   |-- LSCore.SortAndPage/               # Sorting and pagination
|   |   |-- LSCore.SortAndPage.Contracts/
|   |   +-- LSCore.SortAndPage.Domain/
|   |
|   |-- LSCore.Validation/                # Request validation (FluentValidation)
|   |   |-- LSCore.Validation.Contracts/
|   |   +-- LSCore.Validation.Domain/
|   |
|   |-- LICENSE                           # Packed into every NuGet package
|   |-- README.md                         # Packed into every NuGet package
|   |
|   +-- SampleApps/                       # Example applications (not packable), see below
|
|-- tests/                                # See "Tests" below
|
|-- tools/
|   +-- version-upgrade/                  # Node.js tool for synchronized version bumps
|
|-- .csharpierrc                          # CSharpier code formatter configuration
|-- .csharpierignore                      # Keeps csproj/props/targets/config out of CSharpier
|-- .dockerignore                         # Docker build context filter for the sample apps
|-- CLAUDE.md                             # Agent/contributor ground rules
|-- global.json                           # Opts dotnet test into Microsoft.Testing.Platform
|-- stryker-config.json                   # Stryker.NET config (advisory; mirrors tests/mutation)
|-- LSCore.sln                            # Visual Studio solution file
|-- LSCore.sln.DotSettings                # ReSharper/Rider settings (LS abbreviation)
+-- README.md
```

The workflows are described in [Packaging and CI](../releasing/packaging-and-ci.md) and the
version-upgrade tool in [Versioning](../releasing/versioning.md).

---

## Packages

All 28 packages, grouped by module. Entry points are the `Add*` / `Use*` methods a consumer calls
(on the receiver shown) or, where a package has none, its main public types. Dependencies are not
repeated here -- see the [Module Dependency Graph](overview.md#module-dependency-graph).

| Package | Purpose | Entry points |
|---|---|---|
| **Foundation** | | |
| `LSCore.DependencyInjection` | Convention-based assembly scanner and the static `Container.ServiceProvider` locator. See [Dependency Injection](../modules/dependency-injection.md). | `AddLSCoreDependencyInjection()` on `IHostApplicationBuilder`, `UseLSCoreDependencyInjection()` on `IHost`; options via `LSCoreDependencyInjectionOptions` |
| `LSCore.Exceptions` | Exception types that map to HTTP status codes (`LSCoreBadRequestException`, `LSCoreUnauthenticatedException`, `LSCoreForbiddenException`, `LSCoreNotFoundException`, `LSCoreInternalException`). See [Exceptions](../modules/exceptions.md). | The exception classes |
| `LSCore.Exceptions.DependencyInjection` | `LSCoreExceptionsHandleMiddleware`, which turns exceptions into HTTP responses. | `UseLSCoreExceptionsHandler()` on `WebApplication` |
| `LSCore.Logging` | Adds the console and debug log providers. See [Common and Logging](../modules/common-and-logging.md). | `AddLSCoreLogging()` on `WebApplicationBuilder` (returns `ILoggingBuilder`) |
| **Common** | | |
| `LSCore.Common.Contracts` | Shared data types: `LSCoreIdRequest`. | `LSCoreIdRequest` |
| `LSCore.Common.Extensions` | Enum description helpers. | `EnumExtensions.GetDescription()`, `GetDescriptionOrDefault()`, `DefaultValueType` |
| **Auth** -- see [Auth](../modules/auth.md) | | |
| `LSCore.Auth.Contracts` | Contracts shared by every auth mechanism: `ILSCoreAuthEntity`, `LSCoreAuthAttribute`, `LSCoreAuthConfiguration`, `LSCoreAuthContextEntity`, `LSCoreAuthEntityType`, `LSCoreJwt`, and the `LSCoreAuthClaims` / `LSCoreAuthTokenTypes` constants (namespace `LSCore.Auth.Contracts.Constants`). | Types only |
| `LSCore.Auth.Key.Contracts` | API-key auth contracts: `ILSCoreAuthKeyProvider`, `LSCoreAuthKeyConfiguration`, `LSCoreAuthKeyHeaders`. | Types only |
| `LSCore.Auth.Key.DependencyInjection` | `LSCoreAuthKeyMiddleware` and wiring; an internal `DummyLSCoreAuthKeyProvider` backs the provider-less `AddLSCoreAuthKey` overload. | `AddLSCoreAuthKey()` / `AddLSCoreAuthKey<TLSCoreAuthKeyProvider>()` on `WebApplicationBuilder`, `UseLSCoreAuthKey()` on `WebApplication` |
| `LSCore.Auth.UserPass.Contracts` | Username/password auth contracts: `ILSCoreAuthUserPassEntity<TEntityIdentifier>`, `ILSCoreAuthUserPassManager<TEntityIdentifier>`, `ILSCoreAuthUserPassIdentityEntityRepository<TEntityIdentifier>`, `LSCoreAuthUserPassConfiguration`, `LSCoreAuthUserPassTokenValidation` (the `TokenValidationParameters` shared by the bearer handler and the refresh flow). | Types only |
| `LSCore.Auth.UserPass.Domain` | JWT issuing and BCrypt password hashing: `LSCoreAuthUserPassManager<T>`. See [UserPass Tokens](../modules/auth-userpass-tokens.md). | `LSCoreAuthUserPassManager<T>`, `LSCoreAuthUserPassHelpers.HashPassword()` |
| `LSCore.Auth.UserPass.DependencyInjection` | `LSCoreAuthUserPassMiddleware` and JWT Bearer configuration. | `AddLSCoreAuthUserPass<TEntityIdentifier, TAuthPasswordManager, TLSCoreIdentityRepository>()` on `WebApplicationBuilder`, `UseLSCoreAuthUserPass<TEntityIdentifier>()` on `WebApplication` |
| `LSCore.Auth.Role.Contracts` | Role auth contracts: `ILSCoreAuthRoleEntity`, `ILSCoreAuthRoleIdentityEntityRepository`, `ILSCoreAuthRoleManager`, `LSCoreAuthRoleAttribute<TRole>`. | Types only |
| `LSCore.Auth.Role.Domain` | `LSCoreAuthRoleManager<TAuthEntityIdentifier, TRole>`. | `LSCoreAuthRoleManager<,>` |
| `LSCore.Auth.Role.DependencyInjection` | `LSCoreAuthRoleMiddleware` and wiring. | `AddLSCoreAuthRole<>()` on `WebApplicationBuilder`, `UseLSCoreAuthRole<TAuthEntityIdentifier, TRole>()` on `WebApplication` |
| `LSCore.Auth.Permission.Contracts` | Permission auth contracts: `ILSCoreAuthPermissionEntity`, `ILSCoreAuthPermissionIdentityEntityRepository`, `ILSCoreAuthPermissionManager`, `LSCoreAuthPermissionAttribute<TPermission>`. | Types only |
| `LSCore.Auth.Permission.Domain` | `LSCoreAuthPermissionManager<TAuthEntityIdentifier, TPermission>`. | `LSCoreAuthPermissionManager<,>` |
| `LSCore.Auth.Permission.DependencyInjection` | `LSCoreAuthPermissionMiddleware` and wiring. | `AddLSCoreAuthPermission<>()` on `WebApplicationBuilder`, `UseLSCoreAuthPermission<TAuthEntityIdentifier, TPermission>()` on `WebApplication` |
| **Repository** -- see [Repository](../modules/repository.md) | | |
| `LSCore.Repository.Contracts` | Repository interfaces and entity base types: `ILSCoreRepositoryBase<TEntity>`, `ILSCoreDbContext`, `ILSCoreEntity`, `ILSCoreEntityBase`, `ILSCoreEntityMap`, `ILSCoreCurrentUserProvider`, `LSCoreEntity` (`Id`, `IsActive`, `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy`). | Types only |
| `LSCore.Repository` | EF Core implementation: `LSCoreRepositoryBase<TEntity>` (CRUD, soft and hard delete), `LSCoreDbContext<TContext>`, `LSCoreEntityMap<TEntity>`. | `LSCoreRepositoryBase<TEntity>`, `LSCoreExtensions.AddMap<>()` on `EntityTypeBuilder<TEntity>` |
| **Mapper** -- see [Mapper](../modules/mapper.md) | | |
| `LSCore.Mapper.Contracts` | `ILSCoreMapper<TSource, TDestination>` with `ToMapped()`. | Interface only |
| `LSCore.Mapper.Domain` | Extension methods that resolve mappers from `Container.ServiceProvider`. | `ToMapped<TSource, TDestination>()`, `ToMappedList<TSource, TDestination>()` |
| **Validation** -- see [Validation](../modules/validation.md) | | |
| `LSCore.Validation.Contracts` | `ILSCoreValidator<TRequest>`, `LSCoreValidationMessageAttribute`, and validation messages from enums. | `Extensions.GetValidationMessage()` |
| `LSCore.Validation.Domain` | `LSCoreValidatorBase<TRequest>` (extends FluentValidation's `AbstractValidator<T>`); `Validate<T>()` resolves the validator and throws `LSCoreBadRequestException` on failure. | `LSCoreValidatorBase<TRequest>`, `Validate<T>()` |
| **SortAndPage** -- see [Sort and Page](../modules/sort-and-page.md) | | |
| `LSCore.SortAndPage.Contracts` | Request/response models: `LSCoreSortableRequest<TSortColumn>`, `LSCoreSortableAndPageableRequest<TSortColumn>`, `LSCoreSortedAndPagedResponse<T>`, `LSCoreSortRule<T>`, `LSCorePaginationData`. | `QueryableExtensions.SortQuery()`, `SortAndPageQuery()` on `IQueryable<T>` |
| `LSCore.SortAndPage.Domain` | Sorting, pagination and optional mapping into a response. | `ToSortedAndPagedResponse<>()` on `IQueryable<T>` |
| **ApiClient** -- see [API Client](../modules/api-client.md) | | |
| `LSCore.ApiClient.Rest` | Abstract `LSCoreApiClient` base for calling other services, with API-key header support and status-code-to-exception mapping; `LSCoreApiClientRestConfiguration<TClient>` / `ILSCoreApiClientRestConfiguration`. | `LSCoreApiClient`, `HttpClientExtensions.GetAsJsonAsync()` |
| `LSCore.ApiClient.Rest.DependencyInjection` | Registers a typed REST client. | `WebApplicationBuilderExtensions.AddLSCoreApiClientRest<TClient>()` (no `Use*` method) |

---

## LSCore.Build

`src/LSCore.Build/LSCore.Build.csproj` is an aggregator that builds the publishable packages
together. It is not published (it has no `<Description>`) and references 24 of the 28 packages
directly, with a known gap. Its role in the release, and that gap, are described in
[Packaging and CI](../releasing/packaging-and-ci.md).

---

## Sample Applications

`src/SampleApps/` holds one runnable API per feature. None is packable.

| Folder on disk | Project | Demonstrates |
|---|---|---|
| `ApiClient/` | `Sample.ApiClient.Api` | Calling another service through `LSCoreApiClient` |
| `ApiClient/` | `Sample.ApiClient.Backend.Api` | The backend service `Sample.ApiClient.Api` calls |
| `AuthKey/` | `Sample.AuthKey.Api` | API-key authentication |
| `AuthKey/` | `Sample.AuthKeyProvider.Api` | API-key provider implementation |
| `AuthPassword/` | `Sample.AuthUserPass.Api` | Username/password JWT authentication |
| `AuthRole/` | `Sample.AuthRole.Api` | Role-based authorization |
| `AuthPermission/` | `Sample.AuthPermission.Api` | Permission-based authorization |
| `AuthCombined/` | `Sample.AuthCombined.Api` | Combining Key + UserPass authentication (also references the `Sample.AuthKey.Api` project) |
| `Mapper/` | `Sample.Mapper.Api` | Object mapping with `ILSCoreMapper` |
| `Validation/` | `Sample.Validation.Api` | Request validation with `LSCoreValidatorBase` |
| (none -- the project folder sits directly in `SampleApps/`) | `Sample.ValidationWithRepository.Api` | Validators that consult a repository. The repository is the sample's own `UserRepository`, not `LSCore.Repository` -- no sample app references `LSCore.Repository` |
| `SortAndPage/` | `Sample.SortAndPage.Api` | Sorting and pagination |

Every sample app has a `Dockerfile` whose base image tracks the target framework (checked by the
architecture tests). Running them and their ports are covered in
[Development Setup](../contributing/development-setup.md).

---

## Tests

```
tests/
|-- Directory.Build.props             # Shared test settings (net10.0, xUnit v3/MTP, not packable)
|-- TestHostSettings.cs               # Linked into every test project
|-- LSCore.{Module}.Tests/            # One per shipped module (13 projects)
|-- LSCore.Architecture.Tests/        # Public API approval, packaging, layering rules
|   +-- ApprovedApi/                  # *.verified.txt public-surface snapshot per package
|-- LSCore.IntegrationTests/          # Middleware ordering, end-to-end over the sample apps
|-- LSCore.PropertyTests/             # Property-based, concurrency and stress tests
|-- LSCore.TestKit/                   # Shared fixtures (not a test project)
|-- LSCore.Benchmarks/                # BenchmarkDotNet baselines (not a test project, not a CI gate)
|-- mutation/                         # run-mutation-tests.py and the mutants.json catalogue
+-- README.md
```

The 13 module test projects are `ApiClient.Rest`, `Auth.Key`, `Auth.Permission`, `Auth.Role`,
`Auth.UserPass`, `Common`, `DependencyInjection`, `Exceptions`, `Logging`, `Mapper`,
`Repository`, `SortAndPage` and `Validation`. Nothing under `tests/` is packable or referenced
from `LSCore.Build`. What each suite covers and how to run it is in
[Testing](../contributing/testing.md) and `tests/README.md`.

---

## Solution Folders

`LSCore.sln` groups projects into solution folders:

| Solution folder | Contains |
|---|---|
| `LSCore.Auth` | All auth sub-module projects; `LSCore.Auth.Contracts` sits directly in it |
| `LSCore.Auth.UserPass` | Nested under `LSCore.Auth`: UserPass Contracts/Domain/DI |
| `LSCore.Auth.Key` | Nested under `LSCore.Auth`: Key Contracts/DI |
| `LSCore.Auth.Role` | Nested under `LSCore.Auth`: Role Contracts/Domain/DI |
| `LSCore.Auth.Permission` | Nested under `LSCore.Auth`: Permission Contracts/Domain/DI |
| `LSCore.Validation` | Validation Contracts/Domain |
| `LSCore.Mapper` | Mapper Contracts/Domain |
| `LSCore.SortAndPage` | SortAndPage Contracts/Domain |
| `LSCore.Repository` | Repository Contracts/implementation |
| `LSCore.ApiClient` | ApiClient Rest/DI |
| `LSCore.Exceptions` | Exceptions/DI |
| `LSCore.Common` | Common Contracts/Extensions |
| `SampleApps` | All sample applications, in sub-folders `ApiClient`, `AuthCombined`, `AuthKey`, `AuthPermission`, `AuthRole`, `AuthUserPass`, `Mapper`, `SortAndPage`, `Validation`, `ValidationWithRepository` |
| `tests` | All test projects, `LSCore.TestKit` and `LSCore.Benchmarks` |

Top-level projects (not in a solution folder): `LSCore.DependencyInjection`, `LSCore.Build`,
`LSCore.Logging`. Two solution folders differ from disk: `AuthUserPass` is `AuthPassword/` on
disk, and `ValidationWithRepository` has no wrapper folder on disk.
