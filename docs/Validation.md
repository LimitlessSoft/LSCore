# LSCore Validation -- Internal Documentation

This document covers the internal design, implementation details, and integration points of the LSCore Validation module. It is intended for contributors working on the LSCore framework itself.

---

## Module Structure

The validation system is split across two projects following the LSCore Contracts/Domain convention:

```
src/LSCore.Validation/
    LSCore.Validation.Contracts/
        ILSCoreValidator.cs
        LSCoreValidationMessageAttribute.cs
        Extensions.cs
        LSCore.Validation.Contracts.csproj
    LSCore.Validation.Domain/
        LSCoreValidatorBase.cs
        Extensions.cs
        LSCore.Validation.Domain.csproj
```

**Contracts** contains only interfaces, attributes, and helper extensions with zero external dependencies. This allows consumer projects to reference contracts without pulling in FluentValidation or other implementation details.

**Domain** contains the implementation and depends on:
- `LSCore.Validation.Contracts` (the interface it implements)
- `LSCore.DependencyInjection` (for `Container.ServiceProvider` at runtime)
- `LSCore.Exceptions` (for `LSCoreBadRequestException`)
- `FluentValidation` 12.x (the underlying validation engine)
- `Newtonsoft.Json` 13.x (for serializing validation errors)

---

## Validation Pipeline

The validation flow has three phases: registration, invocation, and error handling.

### Phase 1: Registration (Startup)

Registration happens inside `HostApplicationBuilderExtensions.AddServicesFollowingLSCoreValidatorConventions()` in `LSCore.DependencyInjection`:

```csharp
private static void AddServicesFollowingLSCoreValidatorConventions(
    this IHostApplicationBuilder builder,
    Type? type
)
{
    if (type is not { IsClass: true } || type.IsAbstract || type.IsGenericType)
        return;

    var baseType = type.BaseType;
    while (baseType != null)
    {
        if (
            baseType.IsGenericType
            && baseType.GetGenericTypeDefinition().Name.Contains("LSCoreValidatorBase")
        )
        {
            builder.Services.AddSingleton(baseType, type);
            return;
        }
        baseType = baseType.BaseType;
    }
}
```

Key implementation details:

- **Filtered out**: abstract classes, generic types (open or closed), interfaces, and non-class types.
- **Traverses the full inheritance chain**: The method walks up `BaseType` until it finds a generic type whose definition name contains `"LSCoreValidatorBase"`. This means validators can inherit from intermediate base classes and still be discovered. It stops at the *nearest* match, so a user-defined generic base whose name contains `LSCoreValidatorBase` captures the registration (see [Dependency Injection](Dependency-Injection.md#3-lscore-validator-conventions)).
- **Registered as singletons**: Validators are stateless rule definitions, so singleton lifetime is appropriate and avoids repeated allocation.
- **Service key is the base type**: A validator `CreateUserRequestValidator : LSCoreValidatorBase<CreateUserRequest>` is registered as `LSCoreValidatorBase<CreateUserRequest>`, not as the concrete type. This is important because the `Validate()` extension resolves by `LSCoreValidatorBase<T>`.

The scanning is controlled by the `IncludeLSCoreValidators` flag in the internal `LSCore.DependencyInjection.Constants` class, which defaults to `true` and can be disabled via `options.Scan.DisableLSCoreValidators()`. The flag is process-wide static state and is never reset.

### Phase 2: Invocation

The `Validate<T>()` extension method in `LSCore.Validation.Domain.Extensions` is the single entry point:

```csharp
public static void Validate<T>(this T sender)
    where T : class
{
    if (Container.ServiceProvider == null)
        throw new InvalidOperationException(
            "To be able to use Validate method, you must call IHost.UseLSCoreDependencyInjection() as first method after you build application."
        );

    var validator = (LSCoreValidatorBase<T>?)
        Container.ServiceProvider.GetService(typeof(LSCoreValidatorBase<T>));
    if (validator == null)
        throw new InvalidOperationException(
            $"No validator registered for {typeof(T).FullName}. "
                + $"Ensure a class deriving from LSCoreValidatorBase<{typeof(T).Name}> exists in a scanned assembly."
        );

    var validationResult = validator.Validate(sender);
    if (!validationResult.IsValid)
        throw new LSCoreBadRequestException(
            JsonConvert.SerializeObject(validationResult.Errors)
        );
}
```

Step-by-step:

1. **Guard**: Checks that `Container.ServiceProvider` has been set (via `UseLSCoreDependencyInjection()`). Throws `InvalidOperationException` with an instructive message if not.
2. **Resolve**: Uses `GetService` (not `GetRequiredService`) to look up `LSCoreValidatorBase<T>`. If no validator is registered for type `T`, throws `InvalidOperationException` naming the type and the expected `LSCoreValidatorBase<T>` base class.
3. **Execute**: Calls `AbstractValidator<T>.Validate(sender)` from FluentValidation.
4. **Error path**: If `validationResult.IsValid` is false, serializes the `Errors` collection (a `List<ValidationFailure>`) to JSON via `Newtonsoft.Json` and throws `LSCoreBadRequestException` with that JSON as the message.

**`T` is the static type, not the runtime type.** `T` is inferred from the compile-time type of the expression, and the runtime type of the object is never consulted (pinned by `GenericInferenceTests`):

- A `DerivedRequest` held in a `BaseRequest` variable is validated by `LSCoreValidatorBase<BaseRequest>` only; the derived validator's rules silently never run. If no base validator exists, the call throws "No validator registered" even though one exists for the runtime type.
- A value typed as `object` looks up `LSCoreValidatorBase<object>`.
- Because `where T : class` admits interfaces, a validator written against an interface is found only from an interface-typed call site.
- The fix is to name the type argument (`request.Validate<DerivedRequest>()`) or cast at the call site.

### Phase 3: Error Handling

The `LSCoreExceptionsHandleMiddleware` catches `LSCoreBadRequestException` and writes a 400 response:

```csharp
case LSCoreBadRequestException:
    await WriteResponseAsync(context, HttpStatusCode.BadRequest, exception.Message);
    break;
```

The exception message (the JSON array of validation failures) is written directly to the response body. Because the message parses as a JSON array, the middleware sets `Content-Type: application/json; charset=utf-8` (see [Exceptions](Exceptions.md#response-format)).

### Payload shape

Nothing in LSCore declares the body shape -- it is FluentValidation's `ValidationFailure` serialized with default Newtonsoft settings -- yet consumers parse it, so it is effectively public API. `ValidationPayloadTests` snapshots it (`ValidationPayloadTests.Validate_payload_shape_is_stable.verified.txt`) as a guard against FluentValidation upgrades. Each element has exactly these members:

```json
[{"PropertyName":"Name","ErrorMessage":"'Name' must be at least 5 characters.","AttemptedValue":"ab","CustomState":{"Field":"name","Retryable":true},"Severity":1,"ErrorCode":"NAME_TOO_SHORT","FormattedMessagePlaceholderValues":{"MinLength":5,"MaxLength":-1,"TotalLength":2,"PropertyName":"Name","PropertyValue":"ab","PropertyPath":"Name"}}]
```

Known warts, all pinned by tests:

- `Severity` is serialized as an integer (`Error` = 0, `Warning` = 1), not as its name -- no `StringEnumConverter` is configured.
- `AttemptedValue` (and `FormattedMessagePlaceholderValues.PropertyValue`) echo the rejected value unconditionally, so a rule on a secret field such as a password puts the secret in the response body and in any log of the exception message.
- `AttemptedValue` holds the rejected object graph. Newtonsoft's default `ReferenceLoopHandling` is `Error`, so validating a property whose value has a back-reference to itself throws `JsonSerializationException` from inside `Validate()` -- the client gets a 500 instead of a 400.

---

## Extension Method Implementations

### Contracts Extensions (`LSCore.Validation.Contracts.Extensions`)

```csharp
public static string GetValidationMessage(this Enum value)
{
    var type = value.GetType();
    var field = type.GetField(value.ToString());
    var attribute = field?.GetCustomAttribute<LSCoreValidationMessageAttribute>();
    return attribute?.Description ?? value.ToString();
}

public static string GetValidationMessage(this Enum value, params object?[] args) =>
    string.Format(value.GetValidationMessage(), args);
```

- Uses reflection to read `LSCoreValidationMessageAttribute` from enum fields.
- Falls back to `value.ToString()` if the attribute is missing: the member name for a defined member, the number for an undefined value (`(Code)999` gives `"999"`), and the comma-separated names for a `[Flags]` combination (a combination is not a field, so no attribute is read even if each member carries one).
- This fallback differs from `LSCore.Common`'s `EnumExtensions.GetDescription()`, which throws `InvalidOperationException` for a member without a description -- the two helpers are not interchangeable.
- The parameterized overload delegates to `string.Format` with no `IFormatProvider`, so message strings can use `{0}`, `{1}`, etc., and numbers and dates are rendered in the thread's `CurrentCulture`. A placeholder with no matching argument, or unbalanced braces, throws `FormatException`; extra arguments are ignored; a `null` argument renders as an empty string.
- `LSCoreValidationMessageAttribute` derives from `System.ComponentModel.DescriptionAttribute`, which is `AllowMultiple = false`, so a field carries at most one. A plain `[Description]` is not picked up by `GetValidationMessage`.

### Domain Extensions (`LSCore.Validation.Domain.Extensions`)

Contains the single `Validate<T>()` method covered in the pipeline section above.

---

## Integration Points

### With LSCore.DependencyInjection

The validation module has two coupling points with the DI system:

1. **Startup scanning** (`AddServicesFollowingLSCoreValidatorConventions`): Lives in the DI project, not in the validation project. The DI project has direct knowledge of `LSCoreValidatorBase` by name (string match on `"LSCoreValidatorBase"`). This avoids a circular project reference.

2. **Runtime resolution** (`Container.ServiceProvider`): The `Validate()` extension accesses the static `Container.ServiceProvider` property. This is a service locator pattern, chosen to enable the ergonomic `object.Validate()` syntax without requiring constructor-injected validators.

### With LSCore.Exceptions

The only touchpoint is `LSCoreBadRequestException`. The validation module throws it; the exception middleware catches it. There is no compile-time dependency from the exception middleware to the validation module.

### With FluentValidation

`LSCoreValidatorBase<T>` inherits directly from `AbstractValidator<T>`. The full FluentValidation rule API is available to consumers. The framework calls `AbstractValidator<T>.Validate(T instance)` and reads the `ValidationResult` -- no custom validation execution logic is layered on top.

---

## Design Decisions

### Why Contracts and Domain Are Separate Packages

The split allows consumer projects that only need the interface (e.g., for defining contracts in a shared library) to avoid taking a dependency on FluentValidation. The Contracts package has no external NuGet dependencies at all.

### Why Singleton Lifetime for Validators

Validators built with FluentValidation are typically stateless -- they define rules in the constructor and those rules do not change. Singleton registration avoids creating new validator instances on every call, which is important since `Validate()` may be called frequently in request pipelines.

### Why Service Locator Instead of Constructor Injection

The `Validate()` extension method uses the static `Container.ServiceProvider` to resolve validators. This is intentionally a service locator pattern to enable the concise `request.Validate()` call syntax. The alternative -- requiring callers to inject `LSCoreValidatorBase<T>` into their constructors -- would add boilerplate and reduce the ergonomic benefit of the extension method approach.

### Why String-Based Type Name Matching in DI Scanning

The DI scanning method checks `baseType.GetGenericTypeDefinition().Name.Contains("LSCoreValidatorBase")` rather than comparing against the actual `typeof(LSCoreValidatorBase<>)`. This is because the DI project does not reference the validation project (doing so would create a circular dependency). String-based matching is a pragmatic trade-off to keep the dependency graph acyclic.

### Why Newtonsoft.Json Instead of System.Text.Json

The validation module uses `Newtonsoft.Json` with default settings (`JsonConvert.SerializeObject(validationResult.Errors)`) to serialize `ValidationFailure` objects. No rationale for the choice is recorded in the code. Whatever the reason, switching serializers or settings would change the [payload shape](#payload-shape) consumers parse, so it is a breaking change.

### Why InvalidOperationException When No Validator Is Found

When `GetService` returns null (no validator registered for type `T`), the code throws `InvalidOperationException` with a message naming the missing validator. This signals a programming error -- calling `Validate()` on a type without a corresponding validator. It is not a user-facing validation error and should never reach the exception middleware in correct usage.

---

## File Reference

| File | Purpose |
|------|---------|
| `LSCore.Validation.Contracts/ILSCoreValidator.cs` | Marker interface `ILSCoreValidator<TRequest> where TRequest : class` |
| `LSCore.Validation.Contracts/LSCoreValidationMessageAttribute.cs` | Attribute for enum-based validation messages |
| `LSCore.Validation.Contracts/Extensions.cs` | `GetValidationMessage()` extension methods on `Enum` |
| `LSCore.Validation.Domain/LSCoreValidatorBase.cs` | Base class bridging FluentValidation and LSCore |
| `LSCore.Validation.Domain/Extensions.cs` | `Validate<T>()` extension method with service resolution and error throwing |
