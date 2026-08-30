Start both apps: `Sample.ApiClient.Backend.Api` (the downstream service, port 5301) and
`Sample.ApiClient.Api` (the consumer, port 5302).

On the consumer, call `/products` to see an unprotected call go through, `/products-auth`
to see `ProductsApiClient` send its configured LSCore API key, and `/products-auth-anonymous`
to see the second client — registered without a key — get a 401 turned into an
`LSCoreUnauthenticatedException`. The two clients prove each registration keeps its own
configuration.
