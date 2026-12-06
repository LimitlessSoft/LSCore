# LSCore API Client -- Internal Documentation

This document covers the internal design, implementation details, and contributor guidance for the `LSCore.ApiClient.Rest` and `LSCore.ApiClient.Rest.DependencyInjection` packages.

---

## Project Structure

```
src/LSCore.ApiClient/
  LSCore.ApiClient.Rest/
    LSCoreApiClient.cs                      -- Abstract base class
    ILSCoreApiClientRestConfiguration.cs    -- Configuration interface
    LSCoreApiClientRestConfiguration.cs     -- Generic configuration implementation
    HttpClientExtensions.cs                 -- Extension methods for HttpClient
    LSCore.ApiClient.Rest.csproj

  LSCore.ApiClient.Rest.DependencyInjection/
    WebApplicationBuilderExtensions.cs      -- DI registration extension
    LSCore.ApiClient.Rest.DependencyInjection.csproj
```

---

## How Requests Are Built and Sent

### HttpClient Lifecycle

`LSCoreApiClient` creates a new `HttpClient` instance directly in the field initializer:

```csharp
protected readonly HttpClient _httpClient = new();
```

The constructor then configures it:

```csharp
public LSCoreApiClient(ILSCoreApiClientRestConfiguration configuration)
{
    _httpClient.BaseAddress = new Uri(configuration.BaseUrl);
    if (!string.IsNullOrWhiteSpace(configuration.LSCoreApiKey))
        _httpClient.DefaultRequestHeaders.Add(
            LSCoreAuthKeyHeaders.KeyCustomHeader,
            configuration.LSCoreApiKey
        );
}
```

Key points:

- `BaseAddress` is set once from `configuration.BaseUrl`, and the configuration is not read again after construction. All relative URIs used in subsequent requests resolve against this base. `new Uri(...)` requires an absolute URL: a `null` `BaseUrl` throws `ArgumentNullException`, an empty or relative one `UriFormatException`.
- Standard `Uri` resolution applies, so `BaseUrl` needs a trailing slash if it carries a path: with `https://api.test/v1`, a request to `items` goes to `https://api.test/items` (the `/v1` is dropped); with `https://api.test/v1/` it goes to `https://api.test/v1/items`. Pinned by `LSCoreApiClientConstructionTests`.
- The API key header (`X-LS-Key`) is added to `DefaultRequestHeaders`, so it is sent with every request automatically. The header name comes from `LSCoreAuthKeyHeaders.KeyCustomHeader`, a constant defined in `LSCore.Auth.Key.Contracts`.
- The API key is only added when `LSCoreApiKey` is not null, empty, or whitespace (`string.IsNullOrWhiteSpace` check).

### Note on HttpClient Instantiation

The client creates `HttpClient` directly (`new HttpClient()`) rather than using `IHttpClientFactory`. This is a deliberate simplicity trade-off. Because the DI registration configures clients as **transient**, a new `HttpClient` is created per resolution. In high-throughput scenarios, be aware of potential socket exhaustion. If this becomes a concern, the architecture could be extended to accept an `IHttpClientFactory` or use a shared `HttpMessageHandler`.

---

## Error Handling

### HandleStatusCode

The `HandleStatusCode` method is the single point of HTTP-to-exception translation:

```csharp
protected void HandleStatusCode(HttpResponseMessage? response)
{
    if (response == null)
        throw new LSCoreBadRequestException("Response is null.");

    if (response.IsSuccessStatusCode)
        return;

    switch (response.StatusCode)
    {
        case HttpStatusCode.BadRequest:
            throw new LSCoreBadRequestException("Microservice API returned bad request.");
        case HttpStatusCode.Unauthorized:
            throw new LSCoreUnauthenticatedException();
        case HttpStatusCode.Forbidden:
            throw new LSCoreForbiddenException();
        case HttpStatusCode.NotFound:
            throw new LSCoreNotFoundException();
        default:
            throw new LSCoreInternalException(
                $"Microservice API returned unhandled status code {(int)response.StatusCode}."
            );
    }
}
```

Design decisions:

1. **Null response guard.** A null `HttpResponseMessage` is treated as a bad request. This defends against edge cases where a response might not be produced (e.g., transport-level failures caught and swallowed upstream).

2. **Any 2xx is treated as success.** The check is `response.IsSuccessStatusCode`, so 200, 201 Created, 204 No Content, etc. all return without throwing.

3. **All exception types come from `LSCore.Exceptions`.** The exception types map directly to the most common HTTP error semantics:
   - `LSCoreBadRequestException` -- 400 (and the null-response guard)
   - `LSCoreUnauthenticatedException` -- 401
   - `LSCoreForbiddenException` -- 403
   - `LSCoreNotFoundException` -- 404

   The 401, 403 and 404 exceptions are thrown with the parameterless constructor, so their `Message` is the .NET default `Exception of type 'LSCore.Exceptions.LSCoreNotFoundException' was thrown.` (and likewise for the others). When the calling API uses the LSCore exceptions middleware, that string becomes the response body its own caller sees.
   - `LSCoreInternalException` -- every other non-2xx code (3xx, 409, 5xx, ...). The message carries the numeric status code. When the calling API uses the LSCore exceptions middleware, this surfaces to its own caller as a logged 500 with no body, rather than being misreported as a client error.

4. **The response body is not read.** Error details from the downstream service are not included in the exception message. The exceptions use fixed messages (apart from the status code in the `LSCoreInternalException` message). If response body details are needed, concrete clients should read the body before calling `HandleStatusCode`.

---

## HttpClientExtensions -- Implementation Details

### Query string building

Three private helpers turn an anonymous or typed object into a query string using reflection:

- `ConvertToQueryParameters(object obj)` -- joins the formatted pairs of every public property with `&` (no leading `?`).
- `FormatProperty(PropertyInfo, object?)` -- yields the `name=value` pairs for one property.
- `AppendQueryParameters(string requestUri, object obj)` -- attaches the result to the URI with the right separator.

```csharp
private static string ConvertToQueryParameters(object obj) =>
    string.Join(
        "&",
        obj.GetType().GetProperties().SelectMany(p => FormatProperty(p, p.GetValue(obj)))
    );
```

Behavior:

- **Reflection-based.** Uses `GetType().GetProperties()` with no binding flags, i.e. every public instance **and static** property, inherited ones included. This means it works with anonymous types, DTOs, and records. Each getter is invoked once; a getter that throws surfaces wrapped in `TargetInvocationException`, an indexer property throws `TargetParameterCountException`, and a write-only property throws `ArgumentException`.
- **Null filtering.** Properties whose value is null produce no pair. Null elements inside a collection are skipped as well.
- **Collection expansion.** If a property value implements `IEnumerable` (but is not a `string`), each element becomes a separate query parameter with the same key. For example, a property `Tags = new[] { "a", "b" }` produces `Tags=a&Tags=b`. This follows the common convention for passing arrays in query strings.
- **Culture-invariant formatting.** Values are formatted by `Format(PropertyInfo, object)` so the wire format never depends on the host's locale: strings as-is, `bool` as `true`/`false`, `char` as the single character, `DateTime`/`DateTimeOffset`/`DateOnly`/`TimeOnly` in round-trip `"O"` format, `Uri` via `ToString()`, and any other `IFormattable` (numbers, GUIDs, enums) via `ToString(null, CultureInfo.InvariantCulture)`.
- **Complex values are rejected.** A value that is none of the above (a nested object, or an element of a collection of such objects) throws `ArgumentException` naming the offending property, instead of silently emitting its type name.
- **URL encoding.** Both the property name and every value are passed through `HttpUtility.UrlEncode`.
- **Separator handling.** `AppendQueryParameters` returns `requestUri` unchanged if there are no pairs. Otherwise it appends `?`, or `&` when the URI already contains a `?`, or nothing when it already ends in `?` or `&` -- so a URI that already carries a query string is extended rather than made malformed.

### GetAsJsonAsync

```csharp
public static Task<HttpResponseMessage> GetAsJsonAsync(
    this HttpClient client, string requestUri, object obj) =>
    client.GetAsync(AppendQueryParameters(requestUri, obj));
```

Despite its name, `GetAsJsonAsync` neither sends nor deserializes JSON. It appends query parameters derived from `obj` to `requestUri`, performs a plain GET, and returns the `HttpResponseMessage` unchanged -- it does not call `HandleStatusCode` or read the body; the concrete client does both.

---

## DI Registration Details

### WebApplicationBuilderExtensions.AddLSCoreApiClientRest\<TClient\>

```csharp
public static void AddLSCoreApiClientRest<TClient>(
    this WebApplicationBuilder builder,
    LSCoreApiClientRestConfiguration<TClient> configuration
) where TClient : LSCoreApiClient
{
    ArgumentNullException.ThrowIfNull(configuration);

    builder.Services.AddSingleton(configuration);

    builder.Services.AddTransient<TClient>(serviceProvider =>
        ActivatorUtilities.CreateInstance<TClient>(
            serviceProvider,
            serviceProvider.GetRequiredService<LSCoreApiClientRestConfiguration<TClient>>()
        )
    );
}
```

Design decisions:

1. **Configuration as singleton.** The `LSCoreApiClientRestConfiguration<TClient>` instance is registered as a singleton. This is correct because configuration values do not change at runtime, and the generic type parameter ensures each client type gets its own configuration instance from the container.

2. **Client as transient, built by `ActivatorUtilities`.** `TClient` is registered as transient, meaning a new instance is created each time it is resolved. Because `LSCoreApiClient` creates a new `HttpClient` in its field initializer, each resolution produces a fresh `HttpClient`. This avoids issues with stale DNS but introduces potential socket exhaustion under heavy load (see note above).

3. **Generic constraint.** The `where TClient : LSCoreApiClient` constraint ensures only valid client types can be registered.

4. **Null guard.** `ArgumentNullException.ThrowIfNull(configuration)` provides an immediate, descriptive failure at registration time rather than a deferred NullReferenceException during client construction.

5. **Extends WebApplicationBuilder, not IServiceCollection.** The extension targets `WebApplicationBuilder` specifically, tying it to the ASP.NET Core hosting model. This is intentional -- the API client is designed for service-to-service communication in web applications.

### How DI Resolution Works

When `TClient` is resolved from the container:

1. The DI container sees `TClient` is registered as transient with a factory.
2. The factory resolves the singleton `LSCoreApiClientRestConfiguration<TClient>` from the container.
3. It calls `ActivatorUtilities.CreateInstance<TClient>`, passing that configuration as an explicit argument. `ActivatorUtilities` matches it to a constructor parameter typed either as `ILSCoreApiClientRestConfiguration` or as `LSCoreApiClientRestConfiguration<TClient>`, and resolves any other constructor parameters from the container.
4. The `LSCoreApiClient` base constructor runs, setting up `HttpClient`.

The configuration is deliberately **not** registered as `ILSCoreApiClientRestConfiguration`: with several clients registered, a single interface registration would hand every client the last one's configuration. Passing it explicitly keeps each client bound to its own `LSCoreApiClientRestConfiguration<TClient>`, so concrete clients may declare their constructor parameter as either the interface or the closed generic.

---

## Extending the Module

### Adding New HTTP Methods or Patterns

To add support for new HTTP patterns (e.g., PATCH, multipart uploads), create extension methods in `HttpClientExtensions` or add protected methods to `LSCoreApiClient`. If the pattern is broadly useful, add it to the base class. If it is specific to one service, keep it in the concrete client.

### Supporting Additional Status Codes

If a concrete client needs to treat a specific non-2xx code differently (e.g. map 409 Conflict to a domain error instead of `LSCoreInternalException`), it should check for it before calling `HandleStatusCode` rather than modifying the base method.

### Adding Response Body to Exceptions

To include response body details in exceptions, a concrete client can read `response.Content` before calling `HandleStatusCode`, or override the pattern entirely with a custom method:

```csharp
protected async Task HandleStatusCodeWithBody(HttpResponseMessage? response)
{
    if (response == null)
        throw new LSCoreBadRequestException("Response is null.");

    if (response.IsSuccessStatusCode)
        return;

    var body = await response.Content.ReadAsStringAsync();
    // Use body in exception message or custom handling
    HandleStatusCode(response);
}
```

### Migrating to IHttpClientFactory

If socket exhaustion becomes a concern, the module could be updated to use `IHttpClientFactory`. This would require:

1. Removing the `new HttpClient()` field initializer from `LSCoreApiClient`.
2. Accepting `HttpClient` as a constructor parameter (or `IHttpClientFactory`).
3. Updating `AddLSCoreApiClientRest` to use `builder.Services.AddHttpClient<TClient>()` instead of the `AddTransient<TClient>(...)` factory.
4. Configuring the `BaseAddress` and default headers through the `IHttpClientFactory` pipeline.
