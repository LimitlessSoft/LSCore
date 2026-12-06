# Contributing to LSCore

This guide covers everything needed to set up a development environment, understand the branching and release workflow, follow code style standards, and contribute new features or modules.

---

## Development Environment Setup

### Prerequisites

- **.NET 10.0 SDK** -- all projects target `net10.0`
- **Node.js** and **npm** -- required for the version-upgrade tool (`tools/version-upgrade/`)
- **Python 3** -- only for the mutation-testing script (`tests/mutation/run-mutation-tests.py`)
- **CSharpier 1.3.0** as a global dotnet tool (`dotnet tool install --global csharpier --version 1.3.0`) -- the version CI pins
- An IDE with .NET 10 support -- **Visual Studio 2026**, **JetBrains Rider** or **VS Code with C# Dev Kit**
- **Git**, and the **GitHub CLI** (`gh`) for opening PRs and the release scripts

### Getting Started

1. Fork the repository at `https://github.com/LimitlessSoft/LSCore`.

2. Clone your fork:
   ```bash
   git clone https://github.com/<your-username>/LSCore.git
   cd LSCore
   ```

3. Restore dependencies, build and run the tests:
   ```bash
   dotnet restore LSCore.sln
   dotnet build LSCore.sln
   dotnet test LSCore.sln
   ```

4. Install version-upgrade tool dependencies (only needed for version bumps):
   ```bash
   cd tools/version-upgrade
   npm install
   cd ../..
   ```

5. Open `LSCore.sln` in your IDE.

### Working in a Worktree

Maintainers working in the main repository never edit, build or test in the main checkout. Every
task starts by creating a worktree, which cuts a new branch off `origin/advance/<current>` (the
advance branch the main checkout is on, else the highest one on `origin`), creates it without an
upstream so a bare `git push` cannot target the advance branch, and sets up the gitignored bits
(the version-upgrade tool's `node_modules`, copied from the main checkout or `npm install`ed):

```bash
sh .claude/skills/worktree/scripts/new-worktree.sh feature/<topic>
cd ../lscore-<topic>
```

`.claude/skills/worktree/SKILL.md` has the full procedure, the cleanup steps, and what stays shared
across worktrees (the NuGet global cache, the global `csharpier` tool, sample-app ports).

### Running Sample Applications

Sample apps live under `src/SampleApps/`. Each is an ASP.NET Core Web API. Their ports are fixed
in `launchSettings.json` and the same in every worktree, so pass an explicit one to avoid
colliding with an instance that is already running:

```bash
dotnet run --project src/SampleApps/Validation/Sample.Validation.Api --urls http://localhost:5401
```

---

## Branching Strategy

LSCore uses a structured branching model based on advance branches:

1. **`main`** -- The stable release branch. It only receives release merges, and every push to `main` publishes all 28 NuGet packages. Never commit to or open a feature PR against `main`.

2. **`advance/X.X.X`** -- The active development branch for the next version (e.g., `advance/10.0.1`). All `feature/*` and `bugfix/*` branches are created from and merged back into this branch. `advance/*` is protected by a ruleset nobody can bypass: every change -- the release version bump included -- arrives through a pull request with the **Build and test** and **Format** checks green. Direct pushes are rejected; creating a new `advance/*` branch is allowed.

3. **`hotfix/X.X.X.X`** -- Hotfix branches for critical patches to the current release (e.g., `hotfix/9.1.4.1`). Created from `main`, merged back into `main`.

### Contributing Workflow

1. Check the current cycle's `vX.Y.Z - preview` thread and the `vX.Y.Z` label in [Discussions](https://github.com/LimitlessSoft/LSCore/discussions) to see what is being worked on.

2. If you want to implement a new feature, propose it in [Request Feature](https://github.com/LimitlessSoft/LSCore/discussions/categories/request-feature) first to confirm it will be accepted.

3. If you find a bug, report it at [Issues](https://github.com/LimitlessSoft/LSCore/issues).

4. Branch from the current `advance/X.X.X` branch -- in the main repository, via the worktree
   script (see [Working in a Worktree](#working-in-a-worktree)); in a fork:
   ```bash
   git checkout advance/10.0.1
   git checkout -b feature/my-new-feature
   ```

5. Make your changes, commit, and push. Commit subjects are short (50 characters or less),
   imperative and without a trailing period. A body explains the *why* for behaviour changes;
   breaking changes name the version that carries them (`Breaking (10.0.0): ...`). Commits carry
   no tool attribution trailers (`Co-Authored-By: Claude ...`, `Generated with ...`). See
   `.claude/skills/commit/SKILL.md`.

6. Open a Pull Request targeting `advance/X.X.X` (not `main`).

---

## Code Style

### CSharpier Configuration

The project uses [CSharpier](https://csharpier.com/) as the code formatter. Configuration is in `.csharpierrc`:

```json
{
    "printWidth": 100,
    "useTabs": true,
    "tabWidth": 4,
    "endOfLine": "LF"
}
```

Key rules:
- **Indentation**: Tabs (width 4)
- **Line width**: 100 characters
- **Line endings**: LF (Unix-style)

### Running CSharpier

CSharpier is installed as a global tool (version 1.3.0, pinned by the CI **Format** job, which
runs `csharpier check .` on every PR).

Format all files:
```bash
csharpier format .
```

Check formatting without modifying files:
```bash
csharpier check .
```

`.csharpierignore` excludes `*.csproj`, `*.props`, `*.targets` and `*.config`: the version bumper
rewrites every csproj with its own 2-space XML formatting on each release, so don't "fix" that
indentation by hand.

### General Style Conventions

- **Nullable reference types** enabled (`<Nullable>enable</Nullable>`) in all projects.
- **Implicit usings** enabled (`<ImplicitUsings>enable</ImplicitUsings>`).
- **File-scoped namespaces** used throughout (e.g., `namespace LSCore.Validation.Contracts;`).
- **Primary constructors** used where applicable (C# 12 feature).
- **One type per file**, named after the type.
- **Extension methods** usually placed in a class named `Extensions` within the module's namespace (a few don't follow this: `HostApplicationBuilderExtensions` in `LSCore.DependencyInjection`, `WebApplicationBuilderExtensions` in `LSCore.ApiClient.Rest.DependencyInjection`, `HttpClientExtensions` in `LSCore.ApiClient.Rest`, `LSCoreExtensions` in `LSCore.Repository`, `QueryableExtensions` in `LSCore.SortAndPage.Contracts`, `EnumExtensions` in `LSCore.Common.Extensions`).
- The abbreviation `LS` is declared as acceptable in `LSCore.sln.DotSettings` for ReSharper/Rider.

---

## How to Add a New Module

Follow this step-by-step guide to add a new module to LSCore. This example adds a hypothetical `LSCore.Cache` module.

### 1. Create the Project Structure

Determine which layers your module needs:

- **Contracts only**: If the module is purely data types or interfaces.
- **Contracts + Domain**: If it has implementation logic but no ASP.NET middleware.
- **Contracts + Domain + DependencyInjection**: If it requires middleware or explicit DI registration.

Create directories under `src/`:

```
src/LSCore.Cache/
    LSCore.Cache.Contracts/
    LSCore.Cache.Domain/
    LSCore.Cache.DependencyInjection/   (if needed)
```

### 2. Create .csproj Files

Each project needs a `.csproj` with the standard metadata. Use an existing project as a template:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <RepositoryUrl>https://github.com/LimitlessSoft/LSCore</RepositoryUrl>
    <PackageLicenseFile>LICENSE</PackageLicenseFile>
    <PackageRequireLicenseAcceptance>True</PackageRequireLicenseAcceptance>
    <PackageReadmeFile>README.md</PackageReadmeFile>
    <Version>10.0.0</Version>
    <Description>Package containing contracts used by LSCore.Cache.</Description>
  </PropertyGroup>
  <ItemGroup>
    <None Include="..\..\LICENSE">
      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
      <Pack>True</Pack>
      <PackagePath>\</PackagePath>
    </None>
  </ItemGroup>
  <ItemGroup>
    <Content Include="..\..\README.md">
      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
      <Pack>True</Pack>
      <PackagePath>\</PackagePath>
    </Content>
  </ItemGroup>
</Project>
```

### 3. Set Up Dependencies

Follow the layering rules:

- **Contracts**: Reference only external packages or shared LSCore contracts (e.g., `LSCore.Exceptions`). Never reference Domain or DI projects.
- **Domain**: Reference the Contracts project. Optionally reference `LSCore.DependencyInjection` if using the static container.
- **DependencyInjection**: Reference both Contracts and Domain. Add `<FrameworkReference Include="Microsoft.AspNetCore.App" />` if using ASP.NET Core types.

### 4. Define Interfaces (Contracts)

```csharp
namespace LSCore.Cache.Contracts;

public interface ILSCoreCache<TKey, TValue>
{
    TValue? Get(TKey key);
    void Set(TKey key, TValue value);
}
```

### 5. Implement (Domain)

```csharp
using LSCore.Cache.Contracts;

namespace LSCore.Cache.Domain;

public class LSCoreCacheManager<TKey, TValue> : ILSCoreCache<TKey, TValue>
{
    // implementation
}
```

### 6. Wire Up DI (DependencyInjection, if needed)

```csharp
using Microsoft.AspNetCore.Builder;

namespace LSCore.Cache.DependencyInjection;

public static class Extensions
{
    public static void AddLSCoreCache(this WebApplicationBuilder builder)
    {
        // register services
    }

    public static void UseLSCoreCache(this WebApplication app)
    {
        // add middleware if needed
    }
}
```

The architecture tests hold DI packages to this shape: every public extension method on
`WebApplicationBuilder`, `IHostApplicationBuilder`, `WebApplication`, `IHost` or `ILoggingBuilder`
must start with `Add` or `Use`, and every `*.DependencyInjection` package must expose at least one
`AddLSCore*` or `UseLSCore*` method. Register the module's services explicitly here -- the
`LSCore.DependencyInjection` convention scanner only scans the consuming application's assemblies,
not LSCore's own.

### 7. Add to Solution

```bash
dotnet sln LSCore.sln add src/LSCore.Cache/LSCore.Cache.Contracts/LSCore.Cache.Contracts.csproj
dotnet sln LSCore.sln add src/LSCore.Cache/LSCore.Cache.Domain/LSCore.Cache.Domain.csproj
```

### 8. Add to Build Project

Add project references to `src/LSCore.Build/LSCore.Build.csproj` (the architecture tests fail if
a publishable project is neither referenced nor reached transitively from it):

```xml
<ProjectReference Include="..\LSCore.Cache\LSCore.Cache.Contracts\LSCore.Cache.Contracts.csproj"/>
<ProjectReference Include="..\LSCore.Cache\LSCore.Cache.Domain\LSCore.Cache.Domain.csproj"/>
```

### 9. Add to CI/CD Pipeline

Add pack-and-publish jobs for each new package in `.github/workflows/pack-and-publish-nuget.yml`. Copy an existing job block and update paths. The release preflight treats any `src/` csproj with a `<Description>` as publishable and fails if it has no matching job (and the architecture tests check the same), so a missing job is caught -- but only if you run them.

### 10. Register the Package with the Architecture Tests

`tests/LSCore.Architecture.Tests` pins the shape of every published package, and will fail until
the new ones are added:

- **Assembly loading** -- add a `<ProjectReference>` to each new package in
  `tests/LSCore.TestKit/LSCore.TestKit.csproj`. The suite loads every publishable project's
  assembly by name from the test output, and TestKit is what puts them there.
- **Public API approval** -- add a `[Fact]` per package to `PublicApiApprovalTests.cs`, named after
  the package with dots replaced by underscores (`LSCore_Cache_Contracts`) -- that name is how
  `Every_published_package_has_an_approval_test` finds it. Run the tests, and copy each generated
  `ApprovedApi/<Package>.received.txt` over (i.e. rename it to) `ApprovedApi/<Package>.verified.txt`.
  Commit the `.verified.txt` files in the same PR.
- **Dependencies** -- add each package and its NuGet dependencies, with their exact versions, to
  `expectedDependencies` in `DependencyContractTests.cs`.

The same suite also enforces the layering rules, namespace-matches-assembly, middleware naming and
location, a single version and target framework across every project, and the pack metadata
described above.

### 11. Add Tests

Add a `tests/LSCore.Cache.Tests/` project (one test project per shipped module) and add it to the
solution. `tests/Directory.Build.props` supplies the target framework, the xUnit v3 /
Microsoft.Testing.Platform setup, Shouldly and NSubstitute; read `tests/README.md` and
`tests/LSCore.TestKit/README.md` first. Never give a test project a `<Description>` -- the preflight
would treat it as a package. CI enforces coverage floors (95% line, 90% branch) over the shipped
assemblies, so new code without tests can fail the build.

### 12. Create a Sample App (optional but recommended)

Create a sample under `src/SampleApps/Cache/Sample.Cache.Api/` demonstrating usage. Every sample
app needs a `Dockerfile` whose base image matches the target framework, and must not be packable
(no `<Description>`) -- the architecture tests check both.

### 13. Document It

Add an internal page under `docs/` (and link it from `docs/README.md`), and the public usage docs
in the `LSCore-docs` repository -- see [Updating the Documentation](#updating-the-documentation).

---

## How to Add a Feature to an Existing Module

1. Identify which layer the change belongs to:
   - **New interface or data type** --> Contracts
   - **New implementation logic** --> Domain
   - **New middleware or DI registration** --> DependencyInjection

2. Follow existing naming conventions in that project.

3. If adding a new service to a module, register it explicitly in the module's `AddLSCore*`
   method. The `I{ClassName}` convention scanner in `LSCore.DependencyInjection` (transient,
   non-generic, non-abstract classes) runs over the *consuming application's* assemblies, not over
   LSCore's own, so it will not pick up a library service.

4. Mappers implementing `ILSCoreMapper<TSource, TDestination>` and validators extending
   `LSCoreValidatorBase<TRequest>` are auto-registered as singletons by that same scanner -- in
   consumer code (and the sample apps), not inside the library.

5. Add tests in the module's `tests/LSCore.{Module}.Tests` project.

6. If the public surface changed, re-approve the snapshot: copy the failing test's
   `tests/LSCore.Architecture.Tests/ApprovedApi/<Package>.received.txt` over the matching
   `.verified.txt` **in the same PR**, so the API change is reviewable in the diff. A snapshot
   change you did not intend is a breaking change to a published package.

7. Update or create a sample app to demonstrate the new feature.

---

## Testing Approach

The suite lives under `tests/` -- roughly 1,200 tests across one `LSCore.{Module}.Tests` project
per shipped module plus `LSCore.IntegrationTests`, `LSCore.Architecture.Tests` and
`LSCore.PropertyTests`, with shared fixtures in `LSCore.TestKit` and BenchmarkDotNet baselines in
`LSCore.Benchmarks`. `tests/README.md` describes each project and what the numbers are.

```bash
dotnet test LSCore.sln                                   # everything, a few seconds
python3 tests/mutation/run-mutation-tests.py             # mutation testing, a few minutes
python3 tests/mutation/run-mutation-tests.py --unit Pagination
```

Tests use xUnit v3 on Microsoft.Testing.Platform (opted into in `global.json`), with Shouldly and
NSubstitute. In CI:

- **Build and test** (`.github/workflows/build-and-test.yml`) runs on every PR and push to `main`
  and `advance/**`: build, `dotnet test`, and coverage floors of 95% line / 90% branch over the 25
  shipped LSCore assemblies.
- **Format** (same workflow) runs `csharpier check .`.
- **Vulnerable packages** (same workflow) is advisory and never blocks a PR.
- **Mutation testing** (`.github/workflows/mutation-testing.yml`) runs nightly and on demand, not on
  PRs, with a 95% mutation-score floor; it also carries an advisory Stryker.NET job.

---

## PR Process

1. Ensure your branch is up to date with the target `advance/X.X.X` branch.

2. Run CSharpier to format code:
   ```bash
   csharpier format .
   ```

3. Build and test the full solution:
   ```bash
   dotnet build LSCore.sln
   dotnet test LSCore.sln
   ```

4. Push your branch and open a PR targeting `advance/X.X.X`. Always pass the base explicitly --
   `gh` defaults to `main`, which is wrong here:
   ```bash
   gh pr create --base advance/X.X.X --head feature/my-new-feature --title "..."
   ```

5. Keep the description short: one or two sentences on what changed and why (bullets, at most
   four, only for genuinely separable changes). No `## Summary` scaffolding or test plans. Spell
   out breaking changes, naming the version that carries them.

6. Don't put issue references (`Fixes #172`, `#172`) in the body. Link resolved issues through the
   PR's Development panel instead:
   ```bash
   sh .claude/skills/open-pr/scripts/link-issues.sh <pr-number> <issue-number>...
   ```

7. Wait for the **Build and test** and **Format** checks -- the `advance/*` ruleset requires both
   to pass before merging. It does not require an approving review.

`.claude/skills/open-pr/SKILL.md` is the full procedure.

---

## Version Upgrade Process

All LSCore packages share a synchronized version number. Maintainers use the version-upgrade tool to bump versions.

### How It Works

The tool is in `tools/version-upgrade/` and uses Node.js with `fast-xml-parser` to modify `.csproj` files.

### Running a Version Upgrade

From within the `tools/version-upgrade/` directory:

```bash
cd tools/version-upgrade

# Patch version bump (e.g., 10.0.0 -> 10.0.1)
node version-upgrade.js

# Minor version bump (e.g., 10.0.0 -> 10.1.0)
node version-upgrade.js --upgrade-minor

# Major version bump (e.g., 10.0.0 -> 11.0.0). The major tracks the targeted
# .NET version, so this also means retargeting every csproj -- read
# Build-and-Release "Major Releases" before running it.
node version-upgrade.js --upgrade-major
```

The tool will:

1. Read the last released version from `version-upgrade.config`.
2. Increment the patch, minor or major version.
3. Update `<Version>` in every `.csproj` file under `src/LSCore*` (including `LSCore.Build`).
4. Run `version-upgrade.sh` which stages all changes (`git add ../../.`) and commits with the message `"Version upgrade to X.X.X"`.

### Important Notes

- Always run from within the `tools/version-upgrade/` directory.
- Only maintainers should run version upgrades, from a clean tree -- the script stages the whole repository.
- The bump is made on its own `feature/version-bump-X.Y.Z` branch and lands on the advance branch through a PR like any other change; see [Build and Release](Build-and-Release.md#1-bump-the-version).
- The tool scans only projects under top-level `src/` directories whose name contains `LSCore`
  (every package, plus `LSCore.Build`).
- Sample app projects are not versioned by this tool.

---

## Updating the Documentation

LSCore documentation is split in two, and the halves are **not** the same kind of thing:

| Docs | Audience | Content | Where it lives |
|---|---|---|---|
| **Internal docs** | Contributors and maintainers | Architecture, internals, contributing, build/release | `docs/` in this repository (index: [README.md](README.md)) |
| **Public docs site** | Everyone | Usage docs, getting started, API reference, samples | https://core.wiki.limitlesssoft.com |

The internal docs used to be the GitHub wiki of this repository; they now live in-repo under
`docs/`, next to the code they describe, and the wiki is no longer used. The public half used to be
a wiki too and no longer is. `LSCore-docs/wiki` still exists but is a stub that only redirects to
the site -- editing it publishes nothing. The site is a Jekyll build served by GitHub Pages from
`docs/` in the `LSCore-docs` **repository**, on the custom domain in `docs/CNAME`
(`limitlesssoft.github.io/LSCore-docs` redirects there).

### How to Edit

**Internal docs** are ordinary files in this repository, so they change like code: edit
`docs/*.md` in your worktree and include the change in the same pull request into the `advance/*`
branch as the code it describes. If a change makes a page wrong -- a type name, a default, a step
in the release process -- fix the page in that PR. Link between pages with relative paths
(`Build-and-Release.md#release-process`) so the links work on GitHub and in an editor alike; a new
page also gets an entry in `docs/README.md`.

**Public docs** live in a separate repository:

```bash
# Public docs -- an ordinary repo, pages under docs/ with Jekyll front matter
git clone git@github.com:LimitlessSoft/LSCore-docs.git
cd LSCore-docs/docs
# edit files...
git add -A && git commit -m "Update X docs" && git push
```

Public pages carry Jekyll front matter (`layout`, `title`, `nav_order`); keep it when editing, and
copy it from a sibling page when adding one, or the page will not appear in the site navigation.
Pushing to the default branch republishes the site.

### Keeping the Two in Sync

Every time you update the internal docs, consider whether the change also affects the public site. Common cases:

- **New module added** -- add an internal page under `docs/` AND public usage docs to the site
- **API change** (renamed method, changed signature, new parameter) -- update both the internal implementation docs and the public usage docs
- **Architecture or convention change** -- update `docs/`; if it changes how consumers use the library, update the site too
- **Bug fix or internal refactor with no API change** -- `docs/` only, if anything it describes changed
- **Release** -- the public pages state the target framework and current version in prose; this is
  swept automatically by `sync-public-docs.sh` at [step 5 of the release](Build-and-Release.md#5-refresh-the-public-docs),
  so it is not a manual step. Prose that must keep naming an older release needs a
  `<!-- version-sweep:ignore -->` marker around it

When in doubt, update both. The public site should always reflect what consumers need to know.

---

## Communication

- **GitHub Discussions**: For feature requests, questions, and release planning.
  - [Request Feature](https://github.com/LimitlessSoft/LSCore/discussions/categories/request-feature)
  - Release planning: each cycle's `vX.Y.Z - preview` thread, and the `vX.Y.Z` label on its change discussions ([Discussions](https://github.com/LimitlessSoft/LSCore/discussions))
- **GitHub Issues**: For bug reports -- [Issues](https://github.com/LimitlessSoft/LSCore/issues)
- **Discord**: Join at [https://discord.gg/PTWERkBV](https://discord.gg/PTWERkBV)
