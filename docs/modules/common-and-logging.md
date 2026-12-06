# Common and logging

The three small standalone packages: `LSCore.Common.Contracts`, `LSCore.Common.Extensions` and
`LSCore.Logging`. None depends on another LSCore package, and nothing in LSCore depends on them
(see [Architecture overview](../architecture/overview.md)).

## LSCore.Common.Contracts

A single type, `LSCoreIdRequest`, with a `long Id` property and two constructors: parameterless
and `(long id)`. Tests (`tests/LSCore.Common.Tests/LSCoreIdRequest*Tests.cs`) cover model
binding and JSON round-tripping. Nothing else in `src/` uses it. No dependencies.

## LSCore.Common.Extensions

### Enum descriptions

`EnumExtensions` reads `System.ComponentModel.DescriptionAttribute` from enum fields:

| Method | When no description resolves |
|---|---|
| `GetDescription(this Enum value)` | throws `InvalidOperationException` (`No DescriptionAttribute found on {Type}.{value}.`) |
| `GetDescriptionOrDefault(this Enum value, DefaultValueType defaultValueType)` | `Null` → `null`, `Empty` → `""`, `Self` → `value.ToString()` |

"No description resolves" covers three cases: a member without the attribute, a value that is not
a defined member, and a `[Flags]` combination that is not itself a named member (a combination
such as `A | B` has no single field to read). With `Self` the fallback is the raw `ToString()`,
e.g. `"999"` or `"A, B"`, not a member name. `DefaultValueType` is `enum { Null, Empty, Self }`;
an out-of-range value falls through to `null`.

Results are cached per `(Type, name)` in a static `ConcurrentDictionary`, including "no
attribute" results (stored as `null`). Undefined values are not cached, because the field lookup
returns `null` before anything is added. `EnumExtensionsConcurrencyTests` covers concurrent use.
No dependencies.

**Relationship to Validation.** Because it reads `DescriptionAttribute`, `GetDescription` also
picks up `LSCoreValidationMessageAttribute`, which derives from it. The reverse does not hold:
Validation's `GetValidationMessage` reads only `LSCoreValidationMessageAttribute`, ignores a plain
`[Description]`, and falls back to `ToString()` instead of throwing (see
[Validation messages](validation.md#validation-messages)). The two helpers are not
interchangeable.

## LSCore.Logging

One file, `src/LSCore.Logging/Extensions.cs`, with a `FrameworkReference` on
`Microsoft.AspNetCore.App` and no package references. Its only public member:

```csharp
public static ILoggingBuilder AddLSCoreLogging(this WebApplicationBuilder builder)
```

It calls `builder.Logging.AddConsole()` and `builder.Logging.AddDebug()` and returns
`builder.Logging`. It never clears providers, sets filters or a minimum level, so the host's
default providers stay. Calling it twice adds no duplicates (the provider registrations use
`TryAddEnumerable`).

## Known warts

- **`AddLSCoreLogging` is effectively a no-op.** `WebApplication.CreateBuilder` already registers
  the Console and Debug providers, so on a default host the call changes nothing.
- **`GetDescription` vs `GetValidationMessage` disagree** on missing attributes (throw vs fall
  back) and on which attribute they read; see [above](#enum-descriptions).
- **`DefaultValueType` out of range** silently behaves like `Null`.
