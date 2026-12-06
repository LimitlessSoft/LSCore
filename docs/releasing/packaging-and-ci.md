# Packaging and CI

How the 28 projects become 28 NuGet packages: the `LSCore.Build` aggregate, the pack metadata each
csproj carries, the one-job-per-package publish workflow, and every CI workflow in
`.github/workflows/`. The package list itself is in
[Project Structure](../architecture/project-structure.md).

## LSCore.Build

`src/LSCore.Build/LSCore.Build.csproj` is a non-publishable aggregate: no `.cs` files, no
`<Description>` (so the preflight does not treat it as a package), only project references. It
sets `<Configuration>Release</Configuration>` and carries the shared `<Version>`, which the bumper
rewrites with the rest and an architecture test checks. Building it compiles nearly every package
in one step, catching cross-project errors early. It packs nothing.

It references 24 of the 28 packages directly. `LSCore.Auth.Contracts` and
`LSCore.Auth.Key.Contracts` are reached transitively. `LSCore.Common.Contracts` and
`LSCore.Common.Extensions` are **not built by it at all** -- a known gap, recorded in
`knownProjectsMissingFromLSCoreBuild` in
`tests/LSCore.Architecture.Tests/PackagingMetadataTests.cs`. Adding them to `LSCore.Build` makes
that test fail on purpose; delete the entries from the list when you do. CI's **Build and test**
builds the whole `LSCore.sln`, so nothing goes unbuilt in practice.

Any other publishable project missing from `LSCore.Build` (neither referenced nor reached
transitively) fails the same test.

The `README.md` next to the project still describes packing the build output with `tar`. Nothing in
CI or the release scripts does that; treat it as a leftover.

## Pack metadata

Every publishable csproj carries the same metadata. `<Description>` is what marks a project as
publishable -- the release preflight and the architecture tests both key on it, so a non-package
project (tests, samples, `LSCore.Build`) must never have one.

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

The `LICENSE` and `README.md` paths are relative to the csproj and resolve to `src/LICENSE` and
`src/README.md` -- `..\..\` for nested projects, `..\` for top-level ones such as
`LSCore.Logging` -- not to the repository-root `README.md`. `src/README.md` is therefore the readme
of every package on nuget.org. `PackagingMetadataTests.cs` checks every publishable project carries
this metadata. The `<Version>` is the shared one (see [Versioning](versioning.md)), and the csproj
is 2-space indented because the bumper writes it that way.

## One job per package

`.github/workflows/pack-and-publish-nuget.yml` has one independent job per package, 28 in all.
Each runs on `limitless-publish` in the `nuget` environment, installs the SDK, packs, logs in to
nuget.org with `NuGet/login@v1` (see [Trusted publishing](#trusted-publishing)), then pushes with
the key that step returns:

```bash
dotnet pack <project>.csproj -c Release
dotnet nuget push <project dir>/bin/Release/*.nupkg --api-key ${{ steps.login.outputs.NUGET_API_KEY }} --source https://api.nuget.org/v3/index.json --skip-duplicate
```

Publishable projects and jobs must stay **1:1** -- a project with pack metadata but no job would
silently never ship, and a job for a project without metadata is equally wrong. The release
preflight checks both directions, and the architecture tests check the same.

To reproduce a package locally, pack it the same way:

```bash
dotnet pack src/LSCore.DependencyInjection/LSCore.DependencyInjection.csproj -c Release
```

## Trusted publishing

There is no stored NuGet API key. Each publish job swaps GitHub's OIDC token (the workflow grants
`id-token: write`) for a nuget.org key that expires after an hour -- nuget.org Trusted Publishing.
The policy on nuget.org belongs to the `LimitlessSoft` account and matches the repository
`LimitlessSoft/LSCore`, the workflow file name `pack-and-publish-nuget.yml` and the environment
`nuget`; the repo variable `NUGET_USER` is the nuget.org profile name `NuGet/login` logs in as.
Renaming the workflow file or the environment breaks publishing until the policy is updated to
match.

## CI workflows

All workflows run on self-hosted ARC runners (k3s, managed in the private
`LimitlessSoft/ci-runners` repo) and install the `10.0.x` SDK (an architecture test checks every
workflow's `dotnet-version`). LSCore is public, so it never uses the org's `limitless-runners`
pool, which is for private repos and runs a privileged Docker sidecar. It uses two hardened pools
instead: no Docker, no sudo, no access to the cluster or the LAN, internet only.

- `limitless-public`: build-and-test and mutation-testing. Fork pull requests run here, and only
  after a maintainer approves them (the repo requires approval for all external contributors).
- `limitless-publish`: pack-and-publish only. Its runner group accepts nothing but
  `pack-and-publish-nuget.yml` on `main`, and the jobs use the `nuget` environment, which deploys
  only from `main`.

Don't move a job to `limitless-runners`, and don't add a job that needs Docker: neither pool has it.

| Workflow | Trigger | What it does |
|---|---|---|
| `build-and-test.yml` | PRs and pushes to `main` and `advance/**` | **Build and test**, **Format** (the required checks on `advance/*`) and the advisory **Vulnerable packages** scan. Details: [Testing](../contributing/testing.md#ci-gates). |
| `mutation-testing.yml` | Nightly (03:00 UTC) and `workflow_dispatch` | Mutation score with a 95% floor, plus an advisory Stryker.NET job. Not a PR gate. Details: [Testing](../contributing/testing.md#mutation-testing). |
| `pack-and-publish-nuget.yml` | Push to `main`, or `workflow_dispatch` | The 28 pack-and-push jobs above. This is what publishes a release -- see [Release Process](release-process.md). |
