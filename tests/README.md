# The LSCore test suite

Roughly 1,200 tests across sixteen projects mirroring `src/`, plus the shared fixtures in
[`LSCore.TestKit`](LSCore.TestKit/README.md). `dotnet test LSCore.sln` runs everything in a few
seconds; CI runs it on every pull request.

Read `LSCore.TestKit/README.md` before writing a test — in particular the section on LSCore's
process-global DI state, which is the one thing that will make tests flaky if it is ignored.

## Layout

| Project | Covers |
|---|---|
| `LSCore.TestKit` | Shared fixtures. Not a test project. |
| `LSCore.{Module}.Tests` | One per shipped module |
| `LSCore.IntegrationTests` | Middleware ordering and end-to-end flows over the sample apps |
| `LSCore.Architecture.Tests` | Public API approval, packaging metadata, layering rules |
| `LSCore.PropertyTests` | Property-based, concurrency and stress tests |
| `LSCore.Benchmarks` | BenchmarkDotNet baselines. Not a test project, not a CI gate. |

Nothing under `tests/` is packable or referenced from `LSCore.Build`, and no project here declares
a `<Description>` — that is what the release preflight reads as "this ships to nuget.org".

## What the numbers are

Measured on the commit that added this file, so a later reader can tell drift from noise.

- **1,196 tests**, green.
- **100% line and 98.6% branch coverage** over the 25 shipped LSCore assemblies. The CI job filters
  test projects and third-party code out of the report; without that filter the headline number is
  about 26% and describes somebody else's code. Floors are 95% line and 90% branch.
- **100% mutation score**: 47 of 47 scored mutants killed, plus 2 documented equivalent mutants.

## Mutation testing

Coverage says a line ran. Mutation testing asks the only question that matters: if the code were
wrong, would anything fail? Run it with

```sh
python3 tests/mutation/run-mutation-tests.py            # every mutant, about 3 minutes
python3 tests/mutation/run-mutation-tests.py --unit Pagination
```

It replaces one exact piece of source text, builds, runs the test projects that should notice, and
restores the file. The catalogue lives in `tests/mutation/mutants.json` and covers the pure-logic
units where coverage lies most: the permission and role managers, `TotalPages`, `HandleStatusCode`,
the exception-to-status-code switch, and the three DI convention scanners.

Two mutants are marked `equivalent` in the catalogue, each with a written justification for why no
input can observe the change. They are excluded from the score but still executed, so if one ever
becomes observable the run says the justification is stale instead of quietly passing. A mutant
does not go in that list because it was hard to kill.

### Why not Stryker.NET

Stryker is the right tool and its configuration is checked in as `stryker-config.json`, kept in
step with the catalogue so switching over is a one-line change. It cannot drive this suite today:
Stryker runs tests through VSTest and does not support Microsoft.Testing.Platform
([stryker-net#3094](https://github.com/stryker-mutator/stryker-net/issues/3094)), which is the
runner every project here uses via `global.json`. Forced onto a VSTest shim it runs but
misattributes kills — three identical runs over the same twelve mutants reported 33.3%, 33.3% and
8.3% with three different survivor sets, and a mutant that thirteen tests demonstrably fail on came
back as surviving. A wrong mutation score is worse than none, so the number above comes from the
script. `.github/workflows/mutation-testing.yml` keeps an advisory Stryker job so the day upstream
support lands, it turns green there rather than being rediscovered.

## Performance baselines

Not a CI gate — a record of what the hot paths cost, so a regression is visible rather than
inferred.

```sh
dotnet run -c Release --project tests/LSCore.Benchmarks -- --filter '*'
```

Measured on a 24-core Linux workstation, .NET 10, BenchmarkDotNet's short job. Treat these as orders
of magnitude, not as thresholds.

| Benchmark | Result | What it says |
|---|---|---|
| `EnumDescription.CachedMember` | 14.4 ns, 24 B | The `ConcurrentDictionary` cache does its job |
| `EnumDescription.UndefinedValue` | 31.2 ns, 88 B | A cache **miss** is never cached, so undefined values reflect on every call |
| `EnumDescription.FlagCombination` | 45.7 ns, 120 B | Same, and a flags combination can never resolve a description |
| `Mapper.ToMappedList` (1k items) | 152 µs, 313 KB | Resolves the mapper once per element |
| `Mapper.ResolveOnce` (1k items) | 58 µs, 313 KB | Resolving once and reusing it is 2.6× faster |
| `QueryString.ThreeProperties` | 566 ns, 2.3 KB | |
| `QueryString.TenProperties` | 1.6 µs, 5.9 KB | |
| `AssemblyScanning.Scan` | 241–291 µs, 73–125 KB | Paid once at startup, and the predicate barely changes it — every DLL beside the app is loaded before it is consulted |
| `PasswordHashing` work factor 8 | 12 ms | |
| `PasswordHashing` work factor 10 | 48 ms | |
| `PasswordHashing` work factor **12** (the default) | **191 ms** | Deliberate. Each increment doubles it. |

The .NET 9 figures this table previously carried were close enough that nothing here changed
character across the upgrade; the reflection-bound paths (assembly scanning, query string building)
came out somewhat faster, and BCrypt, which is bound by its own work factor rather than by the
runtime, did not move at all.

## Trimming and Native AOT

LSCore is reflection-heavy, so this was measured rather than assumed. Publishing
`Sample.Validation.Api` produced three findings, in descending order of how much they matter.

### A self-contained publish does not start

**This is not a trimming problem.** Any `dotnet publish --self-contained` of an application calling
`AddLSCoreDependencyInjection` aborts before serving a request, trimmed or not:

```
Unhandled exception. System.IO.FileNotFoundException: Could not load file or assembly
'.../System.Private.CoreLib.dll'.
   at System.Reflection.Assembly.LoadFrom(String assemblyFile)
   at LSCore.DependencyInjection.HostApplicationBuilderExtensions.AddLSCoreDependencyInjection(...)
```

`AddLSCoreDependencyInjection` calls `Assembly.LoadFrom` on **every** `*.dll` in the application
base directory before the assembly-name predicate is consulted. A self-contained publish puts the
whole framework in that directory — 316 files against 8 for a framework-dependent one — including
`System.Private.CoreLib.dll`, which cannot be loaded that way.

The same app published framework-dependent starts and serves requests normally. Filtering the file
list by name before loading, rather than after, would fix it.

### Native AOT compiles and then fails at startup

`PublishAot=true` produces a 20 MB binary with 2 `IL3053` warnings, which then dies on the first
line of DI setup:

```
Unhandled exception. System.PlatformNotSupportedException: Operation is not supported on this platform.
   at System.Reflection.Assembly.GetCallingAssembly()
   at LSCore.DependencyInjection.HostApplicationBuilderExtensions.AddLSCoreDependencyInjection(...)
```

`GetCallingAssembly` is unsupported under Native AOT. ASP.NET Core MVC does not support AOT either,
so a controller-based app has a second blocker regardless.

### Trim analysis warnings

`PublishTrimmed=true` succeeds and reports 86 trim warnings for the whole app, **7 of them in
LSCore**, all in `LSCore.DependencyInjection.HostApplicationBuilderExtensions`:

| Code | Count | Cause |
|---|---|---|
| `IL2026` | 2 | `Assembly.LoadFrom` and `Assembly.GetTypes` |
| `IL2070` | 2 | `Type.GetInterfaces()` on an unannotated `Type` |
| `IL2067` | 3 | Passing an unannotated `Type` as an implementation type to `AddTransient`/`AddSingleton` |

### Where that leaves things

LSCore is **framework-dependent only** today. That is a defensible position for a library of this
kind, but it is currently undocumented, and the self-contained failure in particular is a runtime
abort with a confusing message rather than anything a consumer could diagnose. The decision the
issue asked for — annotate with `RequiresUnreferencedCode` or state the limitation in the public
docs — is still open; what is no longer acceptable is silence, which is why this section exists.

## Conventions

- xUnit v3 on Microsoft.Testing.Platform, Shouldly for assertions, NSubstitute for mocks, Verify
  for snapshots, CsCheck for properties.
- Test names read `Method_condition_expectation`.
- Comment where the behaviour is surprising, and say *why* it is worth pinning. A test that pins a
  wart should say so, so nobody "fixes" the test instead of the code.
- Property tests must hold for every value their generator produces. Where the implementation stops
  holding, narrow the generator and write the exclusion down next to it — see
  `LSCore.PropertyTests/PropertyTestConventions.cs`.
