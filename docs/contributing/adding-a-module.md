# Adding a Module or Feature

The checklist for adding a new module (and with it, new NuGet packages) and for extending an
existing module. Missing a step usually means a package that silently never ships, so the build
and the architecture tests catch most of them -- but only if you run them.

## New module

The running example is a hypothetical `LSCore.Cache`.

### 1. Choose the layers

| Layers | When |
|---|---|
| Contracts only | Pure data types or interfaces. |
| Contracts + Domain | Implementation logic, no ASP.NET middleware. |
| Contracts + Domain + DependencyInjection | Needs middleware or explicit DI registration. |

What each layer may reference, and the modules that deviate from this shape, are in the
[Architecture overview](../architecture/overview.md). In short: Contracts never reference Domain
or DependencyInjection; Domain references its Contracts; DependencyInjection references both and
adds `<FrameworkReference Include="Microsoft.AspNetCore.App" />` when it uses ASP.NET Core types.

```
src/LSCore.Cache/
    LSCore.Cache.Contracts/
    LSCore.Cache.Domain/
    LSCore.Cache.DependencyInjection/   (if needed)
```

Names, namespaces and file layout follow [Conventions](conventions.md#naming).

### 2. Create the csproj files

Copy an existing project. Each publishable csproj targets `net10.0`, carries the shared
`<Version>`, and needs the full pack metadata -- `<Description>` above all, since that is what
marks a project as publishable. The template is in
[Packaging and CI](../releasing/packaging-and-ci.md#pack-metadata).

### 3. Wire up DI (DependencyInjection layer, if any)

```csharp
using Microsoft.AspNetCore.Builder;

namespace LSCore.Cache.DependencyInjection;

public static class Extensions
{
	public static void AddLSCoreCache(this WebApplicationBuilder builder)
	{
		// register the module's services explicitly
	}

	public static void UseLSCoreCache(this WebApplication app)
	{
		// add middleware if needed
	}
}
```

The architecture tests hold this shape (see
[Conventions](conventions.md#what-the-architecture-tests-enforce)). Register the module's own
services explicitly: the `LSCore.DependencyInjection` convention scanner runs over the *consuming
application's* assemblies, not LSCore's (see
[Dependency Injection](../modules/dependency-injection.md)).

### 4. Add the projects to the solution

```bash
dotnet sln LSCore.sln add src/LSCore.Cache/LSCore.Cache.Contracts/LSCore.Cache.Contracts.csproj
dotnet sln LSCore.sln add src/LSCore.Cache/LSCore.Cache.Domain/LSCore.Cache.Domain.csproj
```

### 5. Make it publishable

Each new package needs all of these; the
[release skill](../../.claude/skills/release/SKILL.md#adding-a-new-package-to-the-release) lists
the first three.

- [ ] A pack-and-publish job in `.github/workflows/pack-and-publish-nuget.yml` (copy a job, change
      the paths). Projects and jobs must stay 1:1 -- see
      [Packaging and CI](../releasing/packaging-and-ci.md#one-job-per-package).
- [ ] A `<ProjectReference>` from `src/LSCore.Build/LSCore.Build.csproj` -- the architecture tests
      fail if a publishable project is neither referenced nor reached transitively.
- [ ] Pack metadata in the csproj (step 2).
- [ ] A `<ProjectReference>` from `tests/LSCore.TestKit/LSCore.TestKit.csproj`. The architecture
      suite loads every publishable assembly by name from its output, and TestKit is what puts
      them there.
- [ ] A `[Fact]` per package in `tests/LSCore.Architecture.Tests/PublicApiApprovalTests.cs`, named
      after the package with dots replaced by underscores (`LSCore_Cache_Contracts`) -- that name
      is how `Every_published_package_has_an_approval_test` finds it. Run it and approve the
      snapshot (see [Testing](testing.md#approved-public-api)).
- [ ] An entry per package, with its NuGet dependencies and their exact versions, in
      `expectedDependencies` in `tests/LSCore.Architecture.Tests/DependencyContractTests.cs`.

### 6. Add tests

Add one `tests/LSCore.Cache.Tests/` project and add it to the solution. Read
[Testing](testing.md) first: `tests/Directory.Build.props` supplies the framework and test
packages, a test project must never have a `<Description>`, and new code without tests can fail
the coverage floors.

### 7. Add a sample app (recommended)

`src/SampleApps/Cache/Sample.Cache.Api/`. Every sample app needs a `Dockerfile` whose base image
matches the target framework, and must not be packable (no `<Description>`) -- the architecture
tests check both.

### 8. Document it

An internal page under `docs/modules/` linked from [the docs index](../README.md), and public usage
docs in the `LSCore-docs` repository -- in the same PR as the code.

## New feature in an existing module

1. Put the change in the right layer: new interface or data type in Contracts, implementation
   logic in Domain, middleware or DI registration in DependencyInjection.
2. Follow the [naming conventions](conventions.md#naming) already used in that project.
3. Register new library services explicitly in the module's `AddLSCore*` method -- the convention
   scanner will not find them (step 3 above). Mappers and validators are auto-registered by that
   scanner only in consumer code and the sample apps, never inside the library.
4. Add tests to the module's `tests/LSCore.{Module}.Tests` project.
5. If the public surface changed, re-approve the snapshot in the same PR (see
   [Testing](testing.md#approved-public-api)).
6. Update or add a sample app demonstrating the feature.
