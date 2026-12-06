# Validation

How `request.Validate()` finds a FluentValidation validator, runs it and turns failures into an
`LSCoreBadRequestException`, what the resulting error payload looks like, and how enum-based
validation messages are resolved.

**Packages:** `LSCore.Validation.Contracts` (`ILSCoreValidator<TRequest>` marker interface,
`LSCoreValidationMessageAttribute`, `GetValidationMessage` extensions; no external
dependencies) and `LSCore.Validation.Domain` (`LSCoreValidatorBase<TRequest>`, `Validate<T>()`;
FluentValidation 12.x, Newtonsoft.Json 13.x); see
[Architecture overview](../architecture/overview.md). The split lets shared contract libraries
reference the attribute and interface without pulling in FluentValidation.

## Registration

`LSCoreValidatorBase<TRequest>` is simply `AbstractValidator<TRequest>, ILSCoreValidator<TRequest>`
with no members of its own; the full FluentValidation rule API is available and LSCore layers no
execution logic on top.

Validators are not registered by this module. The DI scanner registers every concrete class
deriving (at any depth) from a generic base named `LSCoreValidatorBase` as a **singleton** against
the closed `LSCoreValidatorBase<T>`, not against `ILSCoreValidator<T>`. The rules, the
string-based name match and its edge cases are in
[Dependency injection](dependency-injection.md#conventions). Singleton is appropriate because
FluentValidation validators define their rules in the constructor and are stateless afterwards.

## Validate

`Validate<T>(this T sender) where T : class` in `LSCore.Validation.Domain.Extensions` is the
single entry point. It follows the
[service-locator extension pattern](dependency-injection.md#service-locator-extensions) with
`LSCoreValidatorBase<T>` as the service type:

1. `Container.ServiceProvider` is `null` → `InvalidOperationException`.
2. `GetService(typeof(LSCoreValidatorBase<T>))` returns `null` → `InvalidOperationException`
   ("No validator registered for {FullName}…").
3. `validator.Validate(sender)` (FluentValidation's `AbstractValidator<T>.Validate`).
4. If `!IsValid`: `throw new LSCoreBadRequestException(JsonConvert.SerializeObject(validationResult.Errors))`.

The exceptions middleware returns that message as a 400 with `application/json`, because it
parses as a JSON array (see [Exceptions](exceptions.md#status-mapping)). There is no
compile-time dependency between the middleware and this module; `LSCoreBadRequestException` is
the only touchpoint.

A missing validator is an `InvalidOperationException` rather than a 400 on purpose: calling
`Validate()` on a type without a validator is a programming error, not a client error.

**`T` is the static type.** It is inferred from the compile-time type of the expression; the
runtime type is never consulted (pinned by `GenericInferenceTests`). Calling
`request.Validate<DerivedRequest>()` or casting at the call site is the fix; see
[Known warts](#known-warts) for the consequences.

## Payload shape

Nothing in LSCore declares the body shape: it is FluentValidation's `ValidationFailure` list
serialized with default Newtonsoft settings. Consumers parse it, so it is effectively public API,
and `ValidationPayloadTests` snapshots it
(`ValidationPayloadTests.Validate_payload_shape_is_stable.verified.txt`) as a guard against
FluentValidation upgrades. Each element has exactly these members:

```json
[{"PropertyName":"Name","ErrorMessage":"'Name' must be at least 5 characters.","AttemptedValue":"ab","CustomState":{"Field":"name","Retryable":true},"Severity":1,"ErrorCode":"NAME_TOO_SHORT","FormattedMessagePlaceholderValues":{"MinLength":5,"MaxLength":-1,"TotalLength":2,"PropertyName":"Name","PropertyValue":"ab","PropertyPath":"Name"}}]
```

No rationale for Newtonsoft over System.Text.Json is recorded in the code. Whatever the reason,
changing the serializer or its settings changes this payload and is a breaking change.

## Validation messages

`LSCoreValidationMessageAttribute(string description)` derives from
`System.ComponentModel.DescriptionAttribute`, which is `AllowMultiple = false`, so an enum field
carries at most one.

`GetValidationMessage(this Enum value)` reads `LSCoreValidationMessageAttribute` from the enum
field by reflection and falls back to `value.ToString()` when there is none: the member name for a
defined member, the number for an undefined value (`(Code)999` gives `"999"`), and the
comma-separated names for a `[Flags]` combination (a combination is not a field, so no attribute
is read even if each member has one). A plain `[Description]` is **not** picked up. This differs
from `LSCore.Common.Extensions.GetDescription()`; see
[Common and logging](common-and-logging.md#enum-descriptions).

`GetValidationMessage(this Enum value, params object?[] args)` is
`string.Format(value.GetValidationMessage(), args)` with no `IFormatProvider`: placeholders are
`{0}`, `{1}`, …; numbers and dates render in the thread's `CurrentCulture`; a placeholder with no
argument or unbalanced braces throws `FormatException`; extra arguments are ignored; a `null`
argument renders as an empty string.

## Known warts

- **Static type, not runtime type.** A `DerivedRequest` held in a `BaseRequest` variable is
  validated by `LSCoreValidatorBase<BaseRequest>` only; the derived rules silently never run, and
  with no base validator the call throws "No validator registered" even though one exists for the
  runtime type. A value typed `object` looks up `LSCoreValidatorBase<object>`. Because
  `where T : class` admits interfaces, a validator written against an interface is found only
  from an interface-typed call site. Pinned by `GenericInferenceTests`.
- **`Severity` is an integer** in the payload (`Error` = 0, `Warning` = 1, …); no
  `StringEnumConverter` is configured.
- **Rejected values are echoed.** `AttemptedValue` and
  `FormattedMessagePlaceholderValues.PropertyValue` contain the rejected value unconditionally, so a
  rule on a password field puts the secret in the response body and in any log of the exception
  message.
- **Self-referencing values turn a 400 into a 500.** `AttemptedValue` holds the rejected object
  graph and Newtonsoft's default `ReferenceLoopHandling` is `Error`, so a property value with a
  back-reference to itself makes `Validate()` throw `JsonSerializationException`.
- **Culture-dependent messages.** The `args` overload of `GetValidationMessage` formats with
  `CurrentCulture`.

All payload warts are pinned by `ValidationPayloadTests`.
