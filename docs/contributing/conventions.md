# Conventions

Code formatting, C# style, naming and file layout rules for LSCore source, and which of them the
build enforces.

## CSharpier

[CSharpier](https://csharpier.com/) is the formatter. `.csharpierrc`:

```json
{
    "printWidth": 100,
    "useTabs": true,
    "tabWidth": 4,
    "endOfLine": "LF"
}
```

That is tabs (width 4), 100-character lines and LF line endings.

```bash
csharpier format .   # rewrite
csharpier check .    # what CI's Format job runs on every PR
```

CSharpier is a global tool pinned to 1.3.0 by the CI **Format** job; install that version
(see [Development Setup](development-setup.md#prerequisites)).

`.csharpierignore` excludes `*.csproj`, `*.props`, `*.targets` and `*.config`. The version bumper
rewrites every `src/` csproj with its own 2-space XML formatting on each release (see
[Versioning](../releasing/versioning.md#version-upgrade-tool)), so a csproj formatting gate would
fail every bump. Don't "fix" that indentation by hand.

## C# style

- **Nullable reference types** (`<Nullable>enable</Nullable>`) and **implicit usings**
  (`<ImplicitUsings>enable</ImplicitUsings>`) in all projects.
- **File-scoped namespaces** (`namespace LSCore.Validation.Contracts;`).
- **Primary constructors** where applicable.
- **One type per file**, named after the type.

## Naming

### Projects

- Module root: `LSCore.{Module}` (e.g. `LSCore.Logging`).
- Layers: `LSCore.{Module}.Contracts`, `LSCore.{Module}.Domain`,
  `LSCore.{Module}.DependencyInjection` (what each layer may contain and reference:
  [Architecture overview](../architecture/overview.md)).
- Nested sub-modules: `LSCore.{Module}.{SubModule}.{Layer}` (e.g. `LSCore.Auth.UserPass.Domain`).

### Namespaces

Namespaces follow the project name (`namespace LSCore.Auth.UserPass.Domain;`). A sub-namespace is
allowed; `LSCore.Auth.Contracts.Constants` is the only one in the public API today.

### Types

| Kind | Pattern | Examples |
|---|---|---|
| Interface | `ILSCore{Feature}` | `ILSCoreMapper`, `ILSCoreRepositoryBase`, `ILSCoreAuthKeyProvider` |
| Base class | `LSCore{Feature}Base` | `LSCoreValidatorBase`, `LSCoreRepositoryBase` |
| Entity / model | `LSCore{Feature}` | `LSCoreEntity`, `LSCoreJwt` |
| Exception | `LSCore{HttpStatus}Exception` | `LSCoreBadRequestException`, `LSCoreNotFoundException` |
| Attribute | `LSCore{Feature}Attribute` | `LSCoreAuthAttribute`, `LSCoreValidationMessageAttribute` |
| Configuration | `LSCore{Feature}Configuration` | `LSCoreAuthUserPassConfiguration` |
| Middleware | `LSCore{Feature}Middleware` | `LSCoreExceptionsHandleMiddleware`, `LSCoreAuthKeyMiddleware` |
| Extension methods | a class named `Extensions` in the module's namespace | |

The extension-class rule has exceptions: `HostApplicationBuilderExtensions`
(`LSCore.DependencyInjection`), `WebApplicationBuilderExtensions`
(`LSCore.ApiClient.Rest.DependencyInjection`), `HttpClientExtensions` (`LSCore.ApiClient.Rest`),
`LSCoreExtensions` (`LSCore.Repository`), `QueryableExtensions` (`LSCore.SortAndPage.Contracts`)
and `EnumExtensions` (`LSCore.Common.Extensions`).

### DI entry points

- Registration: `AddLSCore{Feature}()` / `AddLSCore{Feature}<T...>()`.
- Middleware: `UseLSCore{Feature}()` / `UseLSCore{Feature}<T...>()`.

### Abbreviations

`LSCore.sln.DotSettings` declares `LS` an accepted abbreviation, so ReSharper/Rider don't warn on
`LSCore*` names.

### What the architecture tests enforce

`tests/LSCore.Architecture.Tests` fails the build if:

- a public extension method on `WebApplicationBuilder`, `IHostApplicationBuilder`,
  `WebApplication`, `IHost` or `ILoggingBuilder` is not named `Add*` / `Use*`;
- a `*.DependencyInjection` package exposes no `AddLSCore*` or `UseLSCore*` method;
- a middleware class is not named `*Middleware` or lives outside the DependencyInjection layer;
- a public type's namespace does not match its assembly.

The other naming rules above are convention only. The rest of what the suite checks is in
[Testing](testing.md#architecture-tests).

## File organisation

**Contracts** projects hold the interfaces and data types, one per file, named after the type:

```
LSCore.Auth.UserPass.Contracts/
    ILSCoreAuthUserPassEntity.cs
    ILSCoreAuthUserPassIdentityEntityRepository.cs
    ILSCoreAuthUserPassManager.cs
    LSCoreAuthUserPassConfiguration.cs
    LSCoreAuthUserPassTokenValidation.cs
```

**Domain** projects hold the implementations and helpers:

```
LSCore.Auth.UserPass.Domain/
    LSCoreAuthUserPassManager.cs       <-- implements the interface
    LSCoreAuthUserPassHelpers.cs       <-- public static helpers (HashPassword)
```

**DependencyInjection** projects hold the `Add*`/`Use*` extensions and the middleware:

```
LSCore.Auth.UserPass.DependencyInjection/
    Extensions.cs                      <-- Add*() and Use*() methods
    LSCoreAuthUserPassMiddleware.cs    <-- ASP.NET Core middleware
```

Pack metadata in each csproj is covered in
[Packaging and CI](../releasing/packaging-and-ci.md#pack-metadata).
