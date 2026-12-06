# Testing

How the test suite is organised, how public API changes are approved, what the architecture tests
pin down, and which checks gate a pull request. [`tests/README.md`](../../tests/README.md) is the
detailed reference for the suite itself -- per-project coverage, measured numbers, mutation-testing
rationale, benchmarks and test-writing conventions -- and is not repeated here.

## Layout

One `LSCore.{Module}.Tests` project per shipped module, plus:

| Project | Role |
|---|---|
| `LSCore.Architecture.Tests` | Public API approval, packaging, layering and dependency rules -- [below](#architecture-tests). |
| `LSCore.IntegrationTests` | Middleware ordering and end-to-end flows over the sample apps. |
| `LSCore.PropertyTests` | Property-based, concurrency and stress tests. |
| `LSCore.TestKit` | Shared fixtures; also references every package so their assemblies reach the test output. Not a test project. Read [its README](../../tests/LSCore.TestKit/README.md) before writing tests. |
| `LSCore.Benchmarks` | BenchmarkDotNet baselines. Not a test project, not a CI gate. |

Tests use xUnit v3 on Microsoft.Testing.Platform (opted into in `global.json`), with Shouldly and
NSubstitute. `tests/Directory.Build.props` supplies the target framework, the test platform
settings and those packages to every project under `tests/`, and marks them `IsPackable=false`.
No project under `tests/` may declare a `<Description>` -- the release preflight reads that as
"this ships to nuget.org" (see [Packaging and CI](../releasing/packaging-and-ci.md#one-job-per-package)).

```bash
dotnet test LSCore.sln                                   # everything, a few seconds
python3 tests/mutation/run-mutation-tests.py             # mutation testing, a few minutes
python3 tests/mutation/run-mutation-tests.py --unit Pagination
```

## Approved public API

The public surface of every published package is snapshotted in
`tests/LSCore.Architecture.Tests/ApprovedApi/<Package>.verified.txt`, one file per package,
checked by `PublicApiApprovalTests.cs`. A type or member that is not in a snapshot is not public.

When a snapshot test fails, it writes `<Package>.received.txt` next to the snapshot:

- **Intentional change** -- copy the `.received.txt` over the matching `.verified.txt` and commit
  it **in the same PR** as the code, so reviewers see the API change in the diff.
- **Unintentional change** -- it is a breaking change to a published package; fix the code, not
  the snapshot.

A new package gets its first snapshot the same way, once its `[Fact]` exists (see
[Adding a Module](adding-a-module.md#5-make-it-publishable)).

## Architecture tests

Besides API approval, `tests/LSCore.Architecture.Tests` enforces:

- the layering and dependency rules (see [Architecture overview](../architecture/overview.md)),
  and each package's exact NuGet dependencies and versions (`expectedDependencies` in
  `DependencyContractTests.cs`);
- the naming rules listed in [Conventions](conventions.md#what-the-architecture-tests-enforce);
- a single version and a single target framework across every `src/` project, `LSCore.Build`
  included;
- pack metadata on every publishable project, publish-workflow and `LSCore.Build` coverage (see
  [Packaging and CI](../releasing/packaging-and-ci.md));
- framework currency: no csproj left on an old framework, `Microsoft.Extensions.*` and
  `Microsoft.EntityFrameworkCore*` packages on the target major, the right SDK in every workflow,
  and sample Dockerfiles on the matching base image (see
  [Versioning](../releasing/versioning.md#major-releases));
- sample apps are not packable and have a `Dockerfile`.

## CI gates

`.github/workflows/build-and-test.yml` runs on every PR and every push to `main` and
`advance/**`:

- **Build and test** -- Release build of `LSCore.sln`, `dotnet test` under `dotnet-coverage`, and
  coverage floors of **95% line / 90% branch** over the 25 shipped LSCore assemblies (test projects
  and third-party code are filtered out of the report). New code without tests can fail this.
- **Format** -- `csharpier check .` with CSharpier 1.3.0.
- **Vulnerable packages** -- advisory, never blocks.

The first two are the required checks on `advance/*`.

## Mutation testing

`.github/workflows/mutation-testing.yml` runs nightly (03:00 UTC) and on demand -- not on PRs. It
runs `tests/mutation/run-mutation-tests.py` against the catalogue in `tests/mutation/mutants.json`
with a **95%** mutation-score floor, plus an advisory Stryker.NET job (`continue-on-error`). Why the
suite uses its own script instead of Stryker, and how equivalent mutants are handled, is in
[`tests/README.md`](../../tests/README.md#mutation-testing).
