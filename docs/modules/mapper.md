# Mapper

How `ToMapped` / `ToMappedList` resolve and invoke hand-written `ILSCoreMapper<TSource, TDestination>`
classes, and why the module is shaped this way.

**Packages:** `LSCore.Mapper.Contracts` (the `ILSCoreMapper<in TSource, out TDestination>`
interface, no dependencies) and `LSCore.Mapper.Domain` (the extension methods, depends on
`LSCore.DependencyInjection`); see [Architecture overview](../architecture/overview.md). Projects
that only define mappers reference Contracts alone; projects that invoke mapping reference Domain.

## Registration

Not handled by this module. The DI scanner registers every concrete, non-generic class
implementing an interface whose name contains `ILSCoreMapper` as a **singleton** against the
first such closed interface. The rules and their edge cases (substring match, first interface
only) are in [Dependency injection](dependency-injection.md#conventions).

## Resolution

`ToMapped<TSource, TDestination>(this TSource source)` follows the
[service-locator extension pattern](dependency-injection.md#service-locator-extensions) with
`ILSCoreMapper<TSource, TDestination>` as the service type: `InvalidOperationException` if
`Container.ServiceProvider` is `null`, `InvalidOperationException` ("No mapper registered for
<{TSource}, {TDestination}>…") if `GetService` returns `null`, then `mapper.ToMapped(source)`.

Module-specific behaviour (pinned by `ToMappedTests` and `VarianceTests`):

- **No guarding around the call.** A `null` source is passed straight to the mapper, a `null`
  result is returned as-is despite the non-nullable signature, and an exception thrown by the
  mapper propagates unwrapped.
- **Both type arguments are always explicit.** `TDestination` cannot be inferred, and the lookup
  uses those type arguments, never the runtime type of `source`.
- **No variance.** Although the interface is declared `<in TSource, out TDestination>`,
  `GetService` does not apply variance: the call must use exactly the type arguments the mapper
  implements.

`ToMappedList<TSource, TDestination>(this IEnumerable<TSource> sender)` is
`sender.Select(x => x.ToMapped<TSource, TDestination>()).ToList()`. The source is enumerated
once, an empty source never touches the container, and the mapper is looked up once per element
(the same singleton each time, so the cost is the lookup, not an allocation).

## Design decisions

- **Explicit mapper classes, no reflection-based copying** (unlike AutoMapper profiles). Mapping
  logic is visible, debuggable and refactorable, property assignments are compile-time checked,
  and there is no expression-compilation or reflection cost. The trade-off is boilerplate for
  trivial copies.
- **Singletons.** Mappers are expected to be stateless transformation functions. They can take
  constructor dependencies, but those are resolved from the root provider (see
  [Dependency injection](dependency-injection.md#static-service-locator)). `ToMapped` takes only
  the source, so request-scoped data has to travel on the source or the mapping has to happen
  outside `ILSCoreMapper`.
- **Static service provider.** Lets `.ToMapped<A, B>()` be called from any layer without
  injecting anything, at the cost of a static dependency in the extension methods.

## Extending

- New convenience methods (`ToMappedArray`, …) go in `LSCore.Mapper.Domain.Extensions` and
  compose `ToMapped`.
- Async mapping would need a new interface (e.g. with `Task<TDestination> ToMappedAsync(TSource)`),
  a new scanning convention, and async extensions; see
  [Adding a convention](dependency-injection.md#adding-a-convention).
- Scoped mappers are not a lifetime switch: `Container.ServiceProvider` is the root provider, so
  they would need a scope per call.

## Known warts

- **One mapper class, one pair.** A class implementing several `ILSCoreMapper<,>` closings is
  registered for only one of them; `ToMapped` for the others throws "No mapper registered".
- **`null` results escape** the non-nullable `TDestination` return type.
- **Captured dependencies.** A transient dependency of a mapper (every default-convention
  `I{ClassName}` service is transient) lives for the whole process; a scoped one cannot be
  resolved correctly.
