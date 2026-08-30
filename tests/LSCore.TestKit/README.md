# LSCore.TestKit

Shared fixtures for the LSCore test suite. Not a test project and not packable — it carries no
test runner, so `dotnet test` never tries to discover tests in it.

Every test project under `tests/` references this one, and this one references every LSCore
library, so a module test project needs no other project references.

## ⚠️ Global state: read this before writing a DI, validation or mapping test

`LSCore.DependencyInjection.Constants` is a static class of static mutable properties,
`Constants.Configuration.AssembliesToBeScanned` is a static list that **every**
`AddLSCoreDependencyInjection` call appends to, and `Container.ServiceProvider` is a static
settable property.

xUnit runs test classes in parallel. Any test that calls `AddLSCoreDependencyInjection`,
`UseLSCoreDependencyInjection`, `Validate()` or `ToMapped()`, or that reads or writes
`Container.ServiceProvider`, is mutating state shared with every other test in the process.

**So: derive the test class from `GlobalStateTestBase`.**

```csharp
using LSCore.TestKit.GlobalState;

public class MyDiTests : GlobalStateTestBase
{
    [Fact]
    public void Something()
    {
        // Constants and Container.ServiceProvider are at their process-start defaults here,
        // and are reset again when the test finishes — pass or fail.
    }
}
```

That base class joins `[Collection("GlobalState")]`, which is defined with
`DisableParallelization = true`, and resets the state before and after each test.
`GlobalStateFixture` additionally snapshots the state when the collection starts and restores it
when it ends.

`LSCoreGlobalState` exposes the internals directly — LSCore.DependencyInjection grants
`InternalsVisibleTo` to this assembly and to `LSCore.DependencyInjection.Tests` — so no reflection
is needed to read or reset them.

## What's here

| Area | Type | Use it for |
|---|---|---|
| `GlobalState` | `GlobalStateTestBase`, `GlobalStateCollection`, `GlobalStateFixture`, `LSCoreGlobalState` | Isolating LSCore's process-global state (above) |
| `Data` | `SqliteTestDbContextFixture`, `SqliteDbContextFixture<T>` | Anything touching keys, constraints or query translation |
| `Data` | `InMemoryTestDbContextFixture`, `InMemoryDbContextFixture<T>` | Pure LINQ filter logic, nothing else |
| `Data` | `TestEntity`, `TestEntityMap`, `RelatedTestEntity`, `TestDbContext` | The entity/map/context triple repository tests run against |
| `Http` | `MiddlewarePipelineBuilder`, `TestPipeline` | A real ASP.NET Core pipeline on `TestServer`, with the middleware in exactly the order under test |
| `Http` | `AuthEndpointMetadata` | Attaching `[LSCoreAuth]`-style attributes to a test endpoint |
| `Http` | `RecordingHttpMessageHandler` | Asserting request URIs, headers and bodies without a network |
| `Logging` | `CapturingLoggerProvider`, `LogEntry` | Asserting what was logged — and what was not |
| `Auth` | `FakeAuthKeyProvider`, `NullUnsafeAuthKeyProvider`, `ThrowingAuthKeyProvider` | Key middleware paths, with a call count |
| `Auth` | `FakeUserPassRepository<T>`, `FakePermissionRepository<,>`, `FakeRoleRepository<,>` | Manager tests, with lookup counts |
| `Auth` | `JwtTestTokens` | Minting tokens with arbitrary claims, issuer, audience, algorithm and expiry |
| `Time` | `TimeAssertions` | `FakeTimeProvider` for the seams that take one; range assertions for the code that still reads the clock directly |

## Ordering matters in `MiddlewarePipelineBuilder`

Nothing is inserted implicitly — `UseRouting()` and `UseEndpoints()` are explicit steps. That is
deliberate: "auth middleware registered before routing sees no endpoint metadata, so every
endpoint is silently unguarded" is one of the behaviours the suite exists to pin.

```csharp
await using var pipeline = await new MiddlewarePipelineBuilder()
    .ConfigureServices(s => s.AddSingleton<ILSCoreAuthKeyProvider>(new FakeAuthKeyProvider("k")))
    .Use(app => app.UseLSCoreExceptionsHandler())
    .UseRouting()
    .Use(app => app.UseLSCoreAuthKey())
    .MapGet("/guarded", metadata: AuthEndpointMetadata.Auth())
    .UseEndpoints()
    .StartAsync();

var response = await pipeline.Client.GetAsync("/guarded");
```

## Rules for anything under `tests/`

- **Never add a `<Description>`.** The release preflight reads that as "this project is
  publishable" and the packable-projects/workflow-jobs 1:1 check will fail.
- **Never reference a test project from `LSCore.Build`.**
- Test projects live in `tests/`, not `src/`, which is what keeps `tools/version-upgrade` from
  rewriting their `<Version>`.
- Shared properties and package versions live in `tests/Directory.Build.props`.
