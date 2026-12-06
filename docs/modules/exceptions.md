# Exceptions

The LSCore exception types and `LSCoreExceptionsHandleMiddleware`, which turns them into HTTP
responses. This page is the single place that defines which exception maps to which status code.

**Packages:** `LSCore.Exceptions` (the types, no ASP.NET Core dependency) and
`LSCore.Exceptions.DependencyInjection` (the middleware); see the dependency graph in
[Architecture overview](../architecture/overview.md). Source in `src/LSCore.Exceptions/`.

## Exception types

`LSCoreBadRequestException`, `LSCoreUnauthenticatedException`, `LSCoreForbiddenException`,
`LSCoreNotFoundException` and `LSCoreInternalException` all follow the same shape: derive
directly from `System.Exception`, expose a parameterless and a `(string message)` constructor,
and nothing else (no extra properties, no inner-exception constructor, no custom
serialization). The type alone carries the meaning.

- The classes are not sealed and do not derive from one another. The middleware matches with
  type patterns, so a subclass at any depth gets its base type's status code (e.g.
  `UserNotFoundException : LSCoreNotFoundException` is a 404; a subclass of
  `LSCoreInternalException` stays on the silent 500 path). Pinned by `SubclassingTests`.
- The parameterless constructor does **not** give an empty message: `Exception.Message` falls
  back to the .NET default `Exception of type 'LSCore.Exceptions.LSCoreNotFoundException' was thrown.`
  (a `null` message does the same), and that string becomes the response body.

## Status mapping

| Exception (or subclass) | Status | Body | Logged |
|---|---|---|---|
| `LSCoreBadRequestException` | 400 | `exception.Message` | no |
| `LSCoreUnauthenticatedException` | 401 | `exception.Message` | no |
| `LSCoreForbiddenException` | 403 | `exception.Message` | no |
| `LSCoreNotFoundException` | 404 | `exception.Message` | no |
| `LSCoreInternalException` | 500 | empty | `LogError` |
| anything else | 500 | empty | `LogError` |

There is no JSON envelope; the body is the raw message. For the 4xx cases `WriteResponseAsync`
sets the status and, when the message is non-empty, a `Content-Type`:
`application/json; charset=utf-8` if the message parses (with `JsonDocument`) as a JSON object
or array, `text/plain; charset=utf-8` otherwise. A message that merely starts with `{` is served
as text. The guard is `IsNullOrEmpty`, so only `""` writes no body and no content type; a
whitespace-only message is written as `text/plain`.

The JSON case is real: `Validate()` throws `LSCoreBadRequestException` with a serialized JSON
array as its message (see [Validation](validation.md#payload-shape)).

## Middleware

`LSCoreExceptionsHandleMiddleware(RequestDelegate next, ILogger<LSCoreExceptionsHandleMiddleware> logger)`
wraps `await next(context)` in a `try` and hands any exception to `HandleExceptionAsync`, which
runs in this order:

1. **Client disconnect.** `OperationCanceledException` (including `TaskCanceledException`) with
   `context.RequestAborted` signalled is logged at `Debug` and dropped; no status code is set.
2. **Response already started.** Logged at `Error`, then the original exception is rethrown via
   `ExceptionDispatchInfo` so the host aborts the connection. Without this guard the
   `StatusCode` setter would throw and the original exception would be lost.
3. **Unwrap.** A loop peels `AggregateException` with exactly one inner exception and
   `TargetInvocationException` with a non-null inner exception (as produced by `Task.WhenAll`,
   `.Result`/`.Wait()` and reflection). An `AggregateException` with several inner exceptions is
   left alone and becomes a 500.
4. **Switch** on the type, per the [table above](#status-mapping). `LSCoreInternalException` is
   an explicit `case` sharing the `default` section, so the intent (its message may carry
   internal detail: log it, never return it) is visible in code.

The response is not cleared first: the status code is overwritten, but headers set downstream
before the throw stay.

### Registration

`app.UseLSCoreExceptionsHandler()` (an extension on `WebApplication`) is just
`app.UseMiddleware<LSCoreExceptionsHandleMiddleware>()`; no services are registered. The
middleware only sees exceptions thrown after it in the pipeline, so it must come before
anything that throws LSCore exceptions, the auth middlewares in particular. Registered twice,
the inner instance handles the exception and the outer one sees none.

## Adding an exception type

1. Add the class to `src/LSCore.Exceptions/LSCore.Exceptions/` with the same two constructors.
2. Add a `case` above `default` in `HandleExceptionAsync`, calling `WriteResponseAsync` with the
   status code, or, if the message must not reach the client, set the status and log as the
   `LSCoreInternalException` case does.
3. Approve the public API change: copy `ApprovedApi/LSCore.Exceptions.received.txt` over
   `LSCore.Exceptions.verified.txt` in the same PR (see [Testing](../contributing/testing.md)).

## Design decisions

- **Two packages.** Domain and application layers can throw LSCore exceptions without
  depending on ASP.NET Core; only the host references the middleware package.
- **No inner-exception constructor.** The exceptions are lightweight control-flow signals.
  The consequence: an LSCore exception cannot carry a cause (`InnerException` is only settable
  through a `System.Exception` constructor these classes do not expose, not even to
  subclasses), so the original exception has to be logged separately.
- **No envelope; sniff the content type instead.** RFC 9457 `application/problem+json` would
  change every error body consumers already depend on. Declaring the right content type for the
  body already being written fixes typed clients and browsers without a breaking change. A
  structured envelope remains an option for a future major version.
- **Known exceptions are not logged.** 400/401/403/404 are expected outcomes; logging them at
  `Error` would be noise. Only the 500 path logs.
- **500 body is empty** so internal detail cannot leak to the caller.

## Known warts

- **Wrapped disconnects become 500s.** The disconnect check runs before `Unwrap`, so a client
  disconnect wrapped in an `AggregateException` takes the logged-500 path. An
  `OperationCanceledException` without `RequestAborted` signalled (a timeout, a mis-wired token)
  is also a logged 500.
- **The handler's own write is unguarded.** If writing the body fails (e.g. a broken response
  stream), that exception escapes the middleware instead of the mapped status code.
- **Registration order is not checked.** Registered after `UseLSCoreAuthKey()`, an
  unauthenticated request escapes the pipeline as an unhandled `LSCoreUnauthenticatedException`
  instead of a 401 (pinned by `MiddlewareOrderingTests`).
- **Parameterless constructors leak the .NET default message** (with the full type name) into
  4xx bodies. `LSCore.ApiClient.Rest` throws 401/403/404 this way; see
  [API client](api-client.md#error-handling).
