Start both apps: `Sample.ApiClient.Backend.Api` (the downstream service, port 5301) and
`Sample.ApiClient.Api` (the consumer, port 5302).

On the consumer, call `/products` to see an unprotected call go through, `/products-auth`
to see `ProductsApiClient` send its configured LSCore API key, and `/products-auth-anonymous`
to see the second client — registered without a key — get a 401 turned into an
`LSCoreUnauthenticatedException`. The two clients prove each registration keeps its own
configuration.

The consumer takes the backend's address from the `BackendUrl` setting and falls back to
`http://localhost:5301` when it is not set, so the two run together straight from the launch
profiles. `LSCore.IntegrationTests` uses that setting to start the pair on a free port — the
only sample it hosts on a real socket, because `LSCoreApiClient` builds its own `HttpClient`
and so cannot be pointed at an in-memory test server.
