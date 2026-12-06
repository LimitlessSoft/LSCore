# Exceptions Module -- Internal / Contributor Documentation

## Repository Layout

```
src/LSCore.Exceptions/
  LSCore.Exceptions/                          # Core exception classes (no ASP.NET dependency)
    LSCoreBadRequestException.cs
    LSCoreForbiddenException.cs
    LSCoreInternalException.cs
    LSCoreNotFoundException.cs
    LSCoreUnauthenticatedException.cs
    LSCore.Exceptions.csproj
  LSCore.Exceptions.DependencyInjection/      # ASP.NET Core middleware + registration
    Extensions.cs
    LSCoreExceptionsHandleMiddleware.cs
    LSCore.Exceptions.DependencyInjection.csproj
```

The two projects are intentionally separate so that code that only needs to _throw_ exceptions (e.g., domain or application layers) can reference `LSCore.Exceptions` without pulling in ASP.NET Core. The DI package adds the middleware and depends on the core package via a `<ProjectReference>`.

## Exception Classes

Every exception follows an identical pattern:

```csharp
namespace LSCore.Exceptions;

public class LSCore<Name>Exception : Exception
{
    public LSCore<Name>Exception()
        : base() { }

    public LSCore<Name>Exception(string message)
        : base(message) { }
}
```

There are no additional properties, no inner-exception constructors, and no custom serialization. The type itself carries all the semantic meaning; the middleware uses pattern matching on the type to decide the HTTP status code.

The classes are not sealed and do not derive from one another. Because the middleware matches with type patterns, a subclass (at any depth) gets its base type's status code -- e.g. `UserNotFoundException : LSCoreNotFoundException` maps to 404, and a subclass of `LSCoreInternalException` stays on the silent 500 path (pinned by `SubclassingTests`).

The parameterless constructor does **not** produce an empty message: `Exception.Message` falls back to the .NET default `Exception of type 'LSCore.Exceptions.LSCoreNotFoundException' was thrown.` (a `null` message does the same). That string is what the middleware writes as the response body.

## Middleware Internals

### Class: `LSCoreExceptionsHandleMiddleware`

The middleware uses primary constructor injection to receive `RequestDelegate next` and `ILogger<LSCoreExceptionsHandleMiddleware> logger`.

```csharp
public class LSCoreExceptionsHandleMiddleware(
    RequestDelegate next,
    ILogger<LSCoreExceptionsHandleMiddleware> logger
)
```

### Request Flow

```
Incoming Request
      |
      v
  Invoke(HttpContext)
      |
      |--- try: await next(context)
      |         (downstream pipeline runs normally)
      |
      |--- catch(Exception ex): HandleExceptionAsync(context, ex)
                |
                v
          client disconnect?  -> log Debug, stop
          response started?   -> log Error, rethrow original
          unwrap AggregateException(1) / TargetInvocationException (loop)
                |
                v
          switch (exception)
          {
              LSCoreForbiddenException       -> 403 + message body
              LSCoreUnauthenticatedException -> 401 + message body
              LSCoreBadRequestException      -> 400 + message body
              LSCoreNotFoundException        -> 404 + message body
              LSCoreInternalException        -> log + 500
              default                        -> log + 500
          }
```

### `HandleExceptionAsync` Implementation

```csharp
private async Task HandleExceptionAsync(HttpContext context, Exception exception)
{
    if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
    {
        logger.LogDebug(exception, "Request was aborted by the client.");
        return;
    }

    if (context.Response.HasStarted)
    {
        logger.LogError(exception, "The response has already started, ...");
        ExceptionDispatchInfo.Capture(exception).Throw();
    }

    exception = Unwrap(exception);

    switch (exception)
    {
        case LSCoreForbiddenException:
            await WriteResponseAsync(context, HttpStatusCode.Forbidden, exception.Message);
            break;

        case LSCoreUnauthenticatedException:
            await WriteResponseAsync(context, HttpStatusCode.Unauthorized, exception.Message);
            break;

        case LSCoreBadRequestException:
            await WriteResponseAsync(context, HttpStatusCode.BadRequest, exception.Message);
            break;

        case LSCoreNotFoundException:
            await WriteResponseAsync(context, HttpStatusCode.NotFound, exception.Message);
            break;

        case LSCoreInternalException:
        default:
            logger.LogError(exception, exception.Message);
            context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            break;
    }
}
```

Key observations:

- The four mapped 4xx cases write `exception.Message` as the body through `WriteResponseAsync`,
  which sets the status code and, when the message is non-empty, a `Content-Type`:
  `application/json; charset=utf-8` if the message parses as a JSON object or array,
  `text/plain; charset=utf-8` otherwise. Only an explicitly empty message (`""`) writes no body and
  no content type; the guard is `IsNullOrEmpty`, so a whitespace-only message is written as
  `text/plain`.
- The response is not cleared first: the status code is overwritten, but headers set downstream
  before the throw are left in place.
- `LSCoreInternalException` shares the `default` section. It is listed explicitly so the
  intent is visible: its message may carry internal detail, so it is logged and never returned.
- Logging only happens on the 500 path. Known LSCore exceptions (400, 401, 403, 404) are
  considered expected control-flow signals and are not logged.
- A client that disconnects mid-request (`OperationCanceledException`, including
  `TaskCanceledException`, with `RequestAborted` signalled) is logged at `Debug` and otherwise
  ignored -- nothing can be written to a connection that is already gone, and the middleware sets
  no status code. This check runs *before* `Unwrap`, so a disconnect wrapped in an
  `AggregateException` takes the 500 path. An `OperationCanceledException` without
  `RequestAborted` signalled (a timeout, a mis-wired token) is a logged 500.
- If the response has already started, neither the status code nor the body can be changed.
  The original exception is rethrown via `ExceptionDispatchInfo` so the host aborts the
  connection; without this guard the `StatusCode` setter throws and the original exception
  is lost.
- Nothing guards the handler's own write: if writing the body fails (e.g. a broken response
  stream), that exception escapes the middleware instead of the mapped status code.

### `Unwrap`

`Task.WhenAll`, `.Result`/`.Wait()` and reflection-based invocation wrap the exception that
was actually thrown. `Unwrap` peels those off in a loop before the switch runs:

```csharp
case AggregateException { InnerExceptions.Count: 1 } aggregate:
    exception = aggregate.InnerExceptions[0];
case TargetInvocationException { InnerException: { } inner }:
    exception = inner;
```

An `AggregateException` carrying more than one exception is left alone -- there is no single
status code to map it to, so it becomes a 500.

### Registration

`Extensions.cs` provides a single extension method on `WebApplication`:

```csharp
public static void UseLSCoreExceptionsHandler(this WebApplication app)
{
    app.UseMiddleware<LSCoreExceptionsHandleMiddleware>();
}
```

No service registration is needed -- ASP.NET Core resolves the `RequestDelegate` and `ILogger` automatically when the middleware is activated.

The middleware only sees exceptions thrown *after* it in the pipeline, so it must be registered before any middleware that throws LSCore exceptions (the auth middlewares in particular). Registered after `UseLSCoreAuthKey()`, an unauthenticated request escapes the pipeline as an unhandled `LSCoreUnauthenticatedException` instead of a 401 (pinned by `MiddlewareOrderingTests`). Registering it twice is harmless: the inner instance handles the exception and the outer one sees none.

## Response Format

There is no structured JSON envelope. The response is the raw exception message:

| Exception | Status Code | Response Body | Content-Type |
|---|---|---|---|
| `LSCoreBadRequestException` | 400 | `exception.Message` | `application/json` if the message is a JSON object/array, else `text/plain` |
| `LSCoreUnauthenticatedException` | 401 | `exception.Message` | same rule |
| `LSCoreForbiddenException` | 403 | `exception.Message` | same rule |
| `LSCoreNotFoundException` | 404 | `exception.Message` | same rule |
| `LSCoreInternalException` / any other | 500 | Empty | none |

The JSON case is not hypothetical: `Validate()` serialises FluentValidation errors with
`JsonConvert.SerializeObject(validationResult.Errors)` and throws the result as an
`LSCoreBadRequestException` message, so validation failures come back as a JSON array with
`application/json`. Detection parses the message with `JsonDocument` rather than guessing,
so a message that merely starts with `{` is served as text.

The 500 body is empty by design: the message is logged, never returned, so internal detail
cannot leak to the caller.

## How to Add a New Exception Type

1. **Create the exception class** in `LSCore.Exceptions/`:

```csharp
namespace LSCore.Exceptions;

public class LSCoreConflictException : Exception
{
    public LSCoreConflictException()
        : base() { }

    public LSCoreConflictException(string message)
        : base(message) { }
}
```

2. **Add a case** to the `switch` in `LSCoreExceptionsHandleMiddleware.HandleExceptionAsync`:

```csharp
case LSCoreConflictException:
    await WriteResponseAsync(context, HttpStatusCode.Conflict, exception.Message);
    break;
```

Place the new case before the `default` branch. If the exception's message must _not_ reach the client (because it may carry internal detail), set the status code directly and log instead, the way `LSCoreInternalException` does.

3. **Approve the public API change.** The new type changes the public surface of `LSCore.Exceptions`, so `tests/LSCore.Architecture.Tests` will fail until you copy the generated `ApprovedApi/LSCore.Exceptions.received.txt` over `LSCore.Exceptions.verified.txt` in the same PR.

Do not bump `<Version>` by hand: all packages share one synchronized version, which is rewritten across every csproj by `tools/version-upgrade` as part of a release.

## Design Decisions

**Why no inner-exception constructor?**
The exceptions are used as lightweight control-flow signals; the common case is simply `throw new LSCoreBadRequestException("message")`. The consequence is that an LSCore exception cannot carry a cause: `InnerException` is read-only and only settable through a `System.Exception` constructor, which these classes do not expose -- not even to subclasses. The original exception has to be logged separately if it matters.

**Why no JSON response body?**
The module is intentionally minimal. Projects that need a structured error envelope can layer their own middleware on top or replace the handler. Keeping the response format simple avoids coupling to a specific DTO contract.

**Why does `LSCoreInternalException` share the `default` section?**
All truly unexpected exceptions should behave the same way (log + 500), and an internal exception's message may carry detail that must not reach the caller. It is listed as an explicit `case` above `default` purely so that intent is visible in the code -- the behavior is identical either way.

**Why sniff the message instead of returning a structured envelope?**
Returning RFC 9457 `application/problem+json` would change every error body consumers already depend on. Declaring the right content type for the body that is already being written fixes the client-side problem (typed HTTP clients and browsers dispatch on `Content-Type`) without a breaking change. A structured envelope remains an option for a future major version.

**Why are known exceptions not logged?**
Exceptions like 400 and 404 represent normal, expected outcomes (bad input, missing resources). Logging them at `Error` level would create noise. Only unknown/unexpected exceptions (the `default` branch) are logged, since those indicate a genuine problem that needs investigation.

**Why split into two packages?**
Domain and application layers should be able to throw LSCore exceptions without depending on ASP.NET Core. The `LSCore.Exceptions` package has zero framework dependencies beyond `net10.0`. The `LSCore.Exceptions.DependencyInjection` package depends on `Microsoft.AspNetCore.App` and is only needed by the host/startup project.
