# API client

How `LSCoreApiClient` builds its `HttpClient`, how `GetAsJsonAsync` turns an object into a query
string, how non-2xx responses become LSCore exceptions, and how clients are registered.

**Packages:** `LSCore.ApiClient.Rest` (`LSCoreApiClient`, `ILSCoreApiClientRestConfiguration`,
`LSCoreApiClientRestConfiguration<TClient>`, `HttpClientExtensions`) and
`LSCore.ApiClient.Rest.DependencyInjection` (`AddLSCoreApiClientRest<TClient>`); see
[Architecture overview](../architecture/overview.md). Tests: `tests/LSCore.ApiClient.Rest.Tests`.

## Construction

`LSCoreApiClient` is abstract. It creates its client in a field initializer
(`protected readonly HttpClient _httpClient = new(SharedHandler, disposeHandler: false);`) and the
constructor configures it once; the configuration is not read again. Each instance has its own
`HttpClient`, because the base address and default headers live there, but all instances share one
private static `SocketsHttpHandler` — one connection pool for the process
(`PooledConnectionLifetime` of 2 minutes so DNS changes are picked up, `UseCookies = false` so no
client sees another's cookies). Clients are transient and never disposed; with the shared handler
that leaks nothing:

- `BaseAddress = new Uri(configuration.BaseUrl)`. An absolute URL is required: `null` throws
  `ArgumentNullException`, an empty or relative one `UriFormatException`.
- If `LSCoreApiKey` is not null/empty/whitespace, it is added to `DefaultRequestHeaders` under
  `LSCoreAuthKeyHeaders.KeyCustomHeader` (`X-LS-Key`, from `LSCore.Auth.Key.Contracts`), so every
  request carries it.

Standard `Uri` resolution applies to relative request URIs (see [Known warts](#known-warts)).

## GetAsJsonAsync

`HttpClientExtensions.GetAsJsonAsync(this HttpClient client, string requestUri, object obj)` is
`client.GetAsync(AppendQueryParameters(requestUri, obj))`. Despite the name it neither sends nor
reads JSON, and it neither calls `HandleStatusCode` nor reads the body; the concrete client does
both.

Query-string building (private helpers `ConvertToQueryParameters`, `FormatProperty`, `Format`,
`AppendQueryParameters`):

- **Properties.** `obj.GetType().GetProperties()` with no binding flags: every public instance
  **and static** property, inherited ones included, so anonymous types, DTOs and records all
  work. Each getter is invoked once.
- **Nulls.** A `null` property produces no pair; `null` elements inside a collection are skipped.
- **Collections.** A non-`string` `IEnumerable` value becomes one pair per element with the same
  key (`Tags=a&Tags=b`).
- **Formatting is culture-invariant.** Strings as-is; `bool` as `true`/`false`; `char` as the
  character; `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly` in round-trip `"O"` format; `Uri`
  via `ToString()`; any other `IFormattable` (numbers, GUIDs, enums) via
  `ToString(null, CultureInfo.InvariantCulture)`.
- **Complex values are rejected** with an `ArgumentException` naming the property, rather than
  emitting a type name.
- **Encoding.** Names and values go through `HttpUtility.UrlEncode`.
- **Separator.** No pairs: `requestUri` unchanged. Otherwise `?` is appended, or `&` if the URI
  already contains `?`, or nothing if it already ends in `?` or `&`.

## Error handling

`protected void HandleStatusCode(HttpResponseMessage? response)` is the single HTTP-to-exception
translation:

| Response | Throws |
|---|---|
| `null` | `LSCoreBadRequestException("Response is null.")` |
| any 2xx (`IsSuccessStatusCode`) | nothing |
| 400 | `LSCoreBadRequestException("Microservice API returned bad request.")` |
| 401 | `LSCoreUnauthenticatedException()` |
| 403 | `LSCoreForbiddenException()` |
| 404 | `LSCoreNotFoundException()` |
| anything else (3xx, 409, 5xx, …) | `LSCoreInternalException("Microservice API returned unhandled status code {code}.")` |

The response body is never read. When the calling API itself uses the LSCore exceptions
middleware, these surface to *its* caller per [Exceptions](exceptions.md#status-mapping): the
unhandled codes as a logged, bodiless 500 rather than a misreported client error. A concrete
client that needs body details or special handling for a code (e.g. 409) reads
`response.Content` or checks the code before calling `HandleStatusCode`, rather than changing the
base method.

## Registration

```csharp
public static void AddLSCoreApiClientRest<TClient>(
    this WebApplicationBuilder builder,
    LSCoreApiClientRestConfiguration<TClient> configuration
) where TClient : LSCoreApiClient
```

1. `ArgumentNullException.ThrowIfNull(configuration)`, so a missing configuration fails at
   registration rather than as a `NullReferenceException` at construction.
2. The configuration is registered as a **singleton** `LSCoreApiClientRestConfiguration<TClient>`;
   the type argument gives each client its own.
3. `TClient` is registered as **transient** with a factory calling
   `ActivatorUtilities.CreateInstance<TClient>(sp, sp.GetRequiredService<LSCoreApiClientRestConfiguration<TClient>>())`.
   `ActivatorUtilities` matches the explicit configuration to a constructor parameter typed as
   either `ILSCoreApiClientRestConfiguration` or `LSCoreApiClientRestConfiguration<TClient>` and
   resolves the other parameters from the container.

The configuration is deliberately **not** registered as `ILSCoreApiClientRestConfiguration`: with
several clients, one interface registration would hand every client the last one's
configuration.

The extension targets `WebApplicationBuilder`, not `IServiceCollection`: the client is meant for
service-to-service calls from ASP.NET Core applications.

## Design decisions and extending

- **A shared handler instead of `IHttpClientFactory`.** It fixes connection reuse without changing
  the public surface. Moving to the factory would mean dropping the field initializer, taking
  `HttpClient` (or `IHttpClientFactory`) in the constructor, registering with
  `AddHttpClient<TClient>()`, and configuring `BaseAddress` and the key header through the factory
  pipeline. `_httpClient` is part of the approved public surface, so that is a breaking change.
- **No cookies.** Responses' `Set-Cookie` headers are ignored, including within one client
  instance's lifetime. A per-process cookie container would leak one caller's cookies to another.
- New HTTP patterns (PATCH, multipart) go in `HttpClientExtensions` or as protected methods on
  `LSCoreApiClient` if broadly useful; otherwise in the concrete client.

## Known warts

- **`BaseUrl` path without a trailing slash is dropped.** With `https://api.test/v1`, a request to
  `items` goes to `https://api.test/items`; with `https://api.test/v1/` it goes to
  `https://api.test/v1/items`. Pinned by `LSCoreApiClientConstructionTests`.
- **Default exception messages leak type names.** 401/403/404 are thrown with parameterless
  constructors, so the message, and the body the calling API returns if it uses the LSCore
  middleware, is `Exception of type 'LSCore.Exceptions.LSCoreNotFoundException' was thrown.` and
  so on.
- **A null response is reported as a bad request**, i.e. a 400 from the calling API.
- **Reflection failures in query building.** A getter that throws surfaces wrapped in
  `TargetInvocationException`, an indexer property throws `TargetParameterCountException`, a
  write-only property throws `ArgumentException`; static properties are included.
- **Misleading name.** `GetAsJsonAsync` involves no JSON.
