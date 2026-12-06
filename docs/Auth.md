# LSCore Auth Internals

This document covers the internal implementation details of the LSCore Auth system. It is intended for contributors and maintainers.

## Project Structure

The auth system follows a three-layer architecture for each mechanism:

```
LSCore.Auth.<Mechanism>.Contracts         Interfaces, configuration, attributes
LSCore.Auth.<Mechanism>.Domain            Business logic (managers, helpers)
LSCore.Auth.<Mechanism>.DependencyInjection   Middleware, DI extensions
```

The mechanisms are `Key`, `UserPass`, `Role` and `Permission`, all under `src/LSCore.Auth/`, plus the
shared `LSCore.Auth.Contracts` (base attribute, base configuration, auth context, `LSCoreJwt`,
claim constants) -- 12 packages in total. Exceptions to the pattern:

- `Key` has **no Domain project**; its middleware and the internal `DummyLSCoreAuthKeyProvider`
  live in `LSCore.Auth.Key.DependencyInjection`.
- `LSCore.Auth.UserPass.DependencyInjection` does **not** reference `LSCore.Auth.UserPass.Domain`
  (Role and Permission DI do reference their Domain). A consumer passing
  `LSCoreAuthUserPassManager<T>` to `AddLSCoreAuthUserPass` has to reference the Domain package
  as well.

All packages target `net10.0`. The mechanism `Contracts` projects reference `LSCore.Exceptions`
and the DI projects get it transitively; the shared `LSCore.Auth.Contracts` does not reference
it. `LSCore.Auth.Contracts` has a `FrameworkReference` on `Microsoft.AspNetCore.App` because
`LSCoreAuthConfiguration` derives from `AuthenticationSchemeOptions`.

---

## Middleware Pipeline Flow

### Key Auth Middleware (`LSCoreAuthKeyMiddleware`)

```
Request arrives
    |
    +-- Is request already authenticated (ClaimsPrincipal.Identity.IsAuthenticated)?
    |       YES --> skip, call next(context)
    |
    +-- Should verify? (AuthAll == true OR endpoint has LSCoreAuthAttribute)
    |       NO --> skip, call next(context)
    |
    +-- Read X-LS-Key header
    |
    +-- Is header missing, empty or whitespace?
    |       YES + BreakOnFailedAuth  --> throw LSCoreUnauthenticatedException
    |       YES + !BreakOnFailedAuth --> call next(context)
    |
    +-- ValidKeys != null? (backward compatibility path)
    |       YES --> Check if key is in ValidKeys HashSet
    |               Match    --> Set ClaimsPrincipal with "ApiKey" identity
    |               No match --> BreakOnFailedAuth? throw LSCoreUnauthenticatedException
    |       NO  --> Resolve ILSCoreAuthKeyProvider from context.RequestServices
    |               (none registered --> throw InvalidOperationException)
    |               Call authKeyProvider.IsValidKey(key)
    |               true  --> Set ClaimsPrincipal with "ApiKey" identity
    |               false --> BreakOnFailedAuth? throw LSCoreUnauthenticatedException
    |
    +-- call next(context)
```

Key implementation detail: The `ClaimsPrincipal` is set with `new ClaimsIdentity("ApiKey")`. The non-null authentication type string makes `IsAuthenticated` return `true`. With `BreakOnFailedAuth = false` an invalid key is simply ignored: the principal is left as it was and the request continues.

The provider is resolved per request from `context.RequestServices` (it is scoped), not injected into the middleware constructor. If nothing is registered the middleware throws an `InvalidOperationException` telling you to call `builder.AddLSCoreAuthKey<T>()`.

"Should verify" is evaluated against the matched endpoint, so the middleware must run after routing. `WebApplication` adds `UseRouting()` at the start of the pipeline implicitly, but if an application calls `UseRouting()` explicitly *after* `UseLSCoreAuthKey()`, `GetEndpoint()` is `null`, `[LSCoreAuth]` is invisible and (unless `AuthAll` is set) every request passes unchecked with no error (pinned by `AuthKeyGatingTests.Invoke_leaves_an_attributed_endpoint_unguarded_when_registered_before_routing`). The same applies to the UserPass, Role and Permission middlewares. Because `LSCoreAuthRoleAttribute<TRole>` and `LSCoreAuthPermissionAttribute<TPermission>` derive from `LSCoreAuthAttribute`, an endpoint carrying only a role or permission attribute also counts as "should verify" for the Key and UserPass middlewares.

Ordering with UserPass: `UseLSCoreAuthKey()` normally runs **before** `UseLSCoreAuthUserPass<T>()`, which is where `UseAuthentication()` is called. At that point the bearer token has not been read yet, so a request carrying only a JWT looks unauthenticated to the Key middleware and is rejected if `BreakOnFailedAuth` is `true`. That is why the `AuthCombined` sample sets `BreakOnFailedAuth = false` on the key configuration. (Calling `app.UseAuthentication()` before `UseLSCoreAuthKey()` also works: the Key middleware then sees the JWT principal and skips itself.)

### UserPass Auth Middleware (`LSCoreAuthUserPassMiddleware<TAuthEntityIdentifier>`)

`UseLSCoreAuthUserPass<T>()` calls `app.UseAuthentication()` itself and then adds this middleware, so it always runs **after** ASP.NET Core's authentication middleware, which has already validated the JWT Bearer token and populated `context.User`. Consumers should not call `UseAuthentication()` a second time.

```
Request arrives (JWT already validated by ASP.NET auth)
    |
    +-- Should verify? (AuthAll == true OR endpoint has LSCoreAuthAttribute)
    |
    +-- BreakOnFailedAuth AND shouldVerify AND Identity.IsAuthenticated == false?
    |       YES --> throw LSCoreUnauthenticatedException
    |
    +-- Get LSCoreAuthContextEntity<TAuthEntityIdentifier> from DI (GetRequiredService)
    |
    +-- Is identity authenticated with type "AuthenticationTypes.Federation"?
    |       YES --> Read LSCoreAuthClaims.Identifier ("ls:identifier") from claims
    |               |
    |               +-- missing or blank --> leave the auth context empty
    |               +-- Convert string claim to TAuthEntityIdentifier via TypeDescriptor
    |               |     (conversion errors are not caught -- see below)
    |               +-- Set authContextEntity.Identifier = converted value
    |               +-- Set authContextEntity.Type = LSCoreAuthEntityType.User
    |
    +-- call next(context)
```

Known warts, each pinned by `tests/LSCore.Auth.UserPass.Tests/MiddlewareTests.cs`:

- A claim that does not convert to `TAuthEntityIdentifier` (e.g. a token minted for a `string`
  identifier read as `long`), or an identifier type without a `TypeConverter`, throws out of the
  middleware and is answered with **500**, not 401.
- A converter that returns `null` assigns `Identifier = null` and `Type = User`; the auth context
  stays unauthenticated while the bearer handler considers the request authenticated, and
  nothing is logged.

Key implementation detail: The middleware checks for `AuthenticationType: "AuthenticationTypes.Federation"` specifically. This is the default identity type the IdentityModel token handler (used by the JWT Bearer handler) assigns to a successfully validated token; see [Authentication Type String](#authentication-type-string). The middleware does not check `ls:token_type` itself; refresh tokens are already rejected by the bearer handler (see [Token Validation](#token-validation)).

### Role Auth Middleware (`LSCoreAuthRoleMiddleware<TAuthEntityIdentifier, TRole>`)

```
Request arrives
    |
    +-- Does endpoint have LSCoreAuthRoleAttribute<TRole>?
    |       NO --> skip, call next(context)
    |
    +-- Get LSCoreAuthContextEntity from DI (GetRequiredService)
    |
    +-- Is entity type == Key?
    |       YES --> skip, call next(context)  (Key users bypass role checks)
    |
    +-- Is entity NOT authenticated?
    |       YES --> throw LSCoreUnauthenticatedException
    |
    +-- roleManager.IsInRole(identifier, requiredRoles)?
    |       NO --> throw LSCoreForbiddenException
    |
    +-- call next(context)
```

### Permission Auth Middleware (`LSCoreAuthPermissionMiddleware<TAuthEntityIdentifier, TPermission>`)

```
Request arrives
    |
    +-- Does endpoint have LSCoreAuthPermissionAttribute<TPermission>?
    |       NO --> skip, call next(context)
    |
    +-- Get LSCoreAuthContextEntity from DI (GetRequiredService)
    |
    +-- Is entity type == Key?
    |       YES --> skip, call next(context)  (Key users bypass permission checks)
    |
    +-- Is entity NOT authenticated?
    |       YES --> throw LSCoreUnauthenticatedException
    |
    +-- permissionManager.HasPermission(identifier, requireAll, permissions)?
    |       NO --> throw LSCoreForbiddenException
    |
    +-- call next(context)
```

Both middlewares read the attribute with `GetMetadata<T>()`, which returns only the closest attribute of that exact closed generic type: an attribute declared with a different enum than the middleware's `TRole`/`TPermission` is ignored, and an action-level attribute replaces (does not combine with) a controller-level one.

`LSCoreAuthContextEntity<T>` is registered only by `AddLSCoreAuthUserPass`, so the Role and Permission middlewares require the UserPass module to be registered as well; without it `GetRequiredService` throws on the first guarded request. The "type == Key" bypass in both middlewares is effectively unreachable out of the box -- see [Auth Context Propagation](#auth-context-propagation).

`LSCoreAuthPermissionAttribute<TPermission>` has two constructors, `(params TPermission[] permissions)` and `(bool requireAll, params TPermission[] permissions)`; `RequireAll` defaults to `true`, and an empty permission list throws `ArgumentException` when the attribute is constructed. `LSCoreAuthRoleAttribute<TRole>(params TRole[] roles)` has no such guard, but an empty role list never matches (see below), so such an endpoint always answers 403.

---

## JWT Creation and Validation

> The token layout below is what **10.0.0** issues. Earlier versions minted the access
> and refresh tokens through one identical code path, which made a refresh token a fully
> valid bearer credential for its whole 7-day lifetime
> ([#172](https://github.com/LimitlessSoft/LSCore/issues/172)). Tokens issued by earlier
> versions are rejected by 10.0.0.

### Token Types

Both tokens are signed with the same key, so two things separate them:

| | Access token | Refresh token |
|---|---|---|
| `ls:token_type` claim | `access` | `refresh` |
| `aud` | `configuration.Audience` | `configuration.RefreshAudience`, i.e. `{Audience}:refresh` |
| Lifetime | `AccessTokenExpirationMinutes` (default 30) | `RefreshTokenExpirationDays` (default 7) |
| Accepted as a bearer credential | yes | **no** |
| Accepted by `Refresh()` | no | yes |

The claim name and its values are constants in the `LSCore.Auth.Contracts` package, namespace
`LSCore.Auth.Contracts.Constants`: `LSCoreAuthClaims.TokenType`, `LSCoreAuthTokenTypes.Access` /
`.Refresh`.

### Token Creation (in `LSCoreAuthUserPassManager<TEntityIdentifier>`)

`GenerateJwt(identifier, tokenType, audience, expirationInterval)` creates tokens with:

1. **Signing**: `SymmetricSecurityKey` from the `SecurityKey` config, using `HmacSha256`.
2. **Claims**:
   - `sub` (Subject) -- `identifier.ToString()`
   - `jti` (JWT ID) -- `Guid.NewGuid().ToString()` for uniqueness
   - `ls:identifier` -- Custom claim containing the entity identifier (used by middleware to populate auth context)
   - `ls:token_type` -- `access` or `refresh`, see above
3. **Expiration**: `DateTime.Now.Add(expirationInterval)` -- local time, which `JwtSecurityToken`
   converts with `ToUniversalTime()` when writing `exp`. That conversion uses the UTC offset in
   force at the *expiry* instant, so a lifetime that spans a daylight-saving transition comes out
   an hour longer or shorter than configured (pinned as a wart by
   `TokenLifetimeTests.Token_lifetime_drifts_by_the_change_in_local_utc_offset`).
4. **Issuer**: From `LSCoreAuthUserPassConfiguration`. **Audience**: passed per token type.

The `JwtSecurityTokenHandler.WriteToken()` serializes the token. `GenerateJwt` and `IssueTokens` are private; the public surface of the manager is `Authenticate`, `Refresh` and `RevokeRefreshToken` (`ILSCoreAuthUserPassManager<TEntityIdentifier>`).

`IssueTokens(identifier)` is the only place a pair is minted: it generates the access token,
generates the refresh token, persists the refresh token through
`repository.SetRefreshToken(identifier, refreshToken)`, and returns the `LSCoreJwt`. Both
`Authenticate` and `Refresh` end there, so **every issued pair rotates the persisted refresh
token**.

### Configuration validated at startup

`AddLSCoreAuthUserPass` validates the configuration before registering anything and throws `ArgumentException` if:

- `SecurityKey` is shorter than `LSCoreAuthUserPassConfiguration.MinSecurityKeyBytes` (16 UTF-8 bytes, the HS256 minimum). Without this check the mistake would only surface as an opaque `IDX10653` on the first login.
- `Issuer` or `Audience` is null, empty or whitespace.

### Token Validation

`LSCoreAuthUserPassTokenValidation` (in `LSCore.Auth.UserPass.Contracts`) builds the
`TokenValidationParameters` for both paths, so the bearer handler and the refresh flow cannot
drift apart:

| Factory | Used by | `ValidAudience` |
|---|---|---|
| `CreateAccessTokenParameters(configuration)` | `AddJwtBearer()` in `Extensions.AddLSCoreAuthUserPass` | `configuration.Audience` |
| `CreateRefreshTokenParameters(configuration)` | `LSCoreAuthUserPassManager.Refresh` | `configuration.RefreshAudience` |

Everything else is identical between the two:

| Parameter | Value |
|-----------|-------|
| `ValidIssuer` | From config |
| `IssuerSigningKey` | `SymmetricSecurityKey` from config `SecurityKey` |
| `RequireExpirationTime` | `true` |
| `ClockSkew` | From config `TokenSkew` (default 5 min) |
| `ValidateIssuer` | `true` |
| `ValidateAudience` | `true` |
| `ValidateLifetime` | `true` |
| `ValidateIssuerSigningKey` | `true` |

On top of the parameters, `AddLSCoreAuthUserPass` installs a `JwtBearerEvents.OnTokenValidated`
handler that calls `context.Fail(...)` unless `ls:token_type` is exactly `access`.

A refresh token presented as a bearer token is therefore rejected twice over, and either layer
alone is enough:

- **Audience** -- the refresh audience is not the API audience, so `ValidateAudience` fails.
  This holds even for a bearer handler a consumer configured themselves from
  `configuration.Audience`.
- **Token type claim** -- the `OnTokenValidated` check fails anything not typed `access`,
  including pre-10.0.0 tokens, which carry no `ls:token_type` at all.

### Authentication Flow

```
Authenticate(identifier, password)
    |
    +-- Look up entity via repository.GetOrDefault(identifier)
    |       null --> throw LSCoreForbiddenException
    |
    +-- VerifyPassword(identifier, password, entity.Password)
    |       stored hash null/blank       --> throw LSCoreForbiddenException
    |       BCrypt.EnhancedVerify        true  --> continue
    |       BCrypt.Verify (legacy retry) false --> throw LSCoreForbiddenException
    |                                    true  --> log warning; accept only if
    |                                              AllowLegacyBCryptHashes, else
    |                                              throw LSCoreForbiddenException
    |       unusable hash (see below)    --> throw LSCoreForbiddenException
    |
    +-- IssueTokens(entity.Identifier)
            |
            +-- GenerateJwt(identifier, access,  Audience,        AccessTokenExpirationMinutes)
            +-- GenerateJwt(identifier, refresh, RefreshAudience, RefreshTokenExpirationDays)
            +-- repository.SetRefreshToken(identifier, refreshToken)
            +-- return LSCoreJwt { AccessToken, RefreshToken }
```

### Refresh Flow

```
Refresh(refreshToken)
    |
    +-- JwtSecurityTokenHandler.ValidateToken(refreshToken, CreateRefreshTokenParameters(config))
    |       SecurityTokenException / ArgumentException --> throw LSCoreForbiddenException
    |
    +-- ls:token_type == "refresh"?
    |       no --> throw LSCoreForbiddenException
    |
    +-- Read ls:identifier, convert via TypeDescriptor
    |       missing or not convertible --> throw LSCoreForbiddenException
    |
    +-- Look up entity via repository.GetOrDefault(identifier)
    |       null --> throw LSCoreForbiddenException
    |
    +-- entity.RefreshToken equals the presented token?
    |   (CryptographicOperations.FixedTimeEquals, so the comparison is constant time)
    |       no --> throw LSCoreForbiddenException
    |
    +-- IssueTokens(entity.Identifier)   -- rotates the persisted refresh token
```

The stored-value comparison is what gives rotation and revocation their teeth: a refresh token
that was already exchanged no longer matches what is persisted, so replaying it fails.

Note that the presented token is compared against the persisted one, not merely validated. An
implementation of `SetRefreshToken` that drops the value on the floor makes every `Refresh` call
fail, by design.

### Revocation

`RevokeRefreshToken(identifier)` calls `repository.SetRefreshToken(identifier, null)`. This is
why `SetRefreshToken` takes a `string?`. A `null` persisted value never matches a presented
token, so `Refresh` fails from then on and the entity has to authenticate with credentials
again.

Access tokens already handed out stay valid until they expire -- there is no token blacklist --
so `AccessTokenExpirationMinutes` is what bounds the window after a revocation.

### Password Hashing

`LSCoreAuthUserPassHelpers.HashPassword()` uses BCrypt.Net's **enhanced** hashing with a fixed work factor, `LSCoreAuthUserPassConfiguration.DefaultPasswordHashWorkFactor` (12):

```csharp
public static string HashPassword(
    string rawPassword,
    int workFactor = LSCoreAuthUserPassConfiguration.DefaultPasswordHashWorkFactor
)
```

An overload takes the configuration instead and uses its `PasswordHashWorkFactor`. The work factor is validated against BCrypt's accepted range (4-31) and an out-of-range value throws `ArgumentOutOfRangeException`.

Up to and including 9.1.5 the work factor was `Random.Shared.Next(8, 12)`. That was wrong on two counts: 8 is below the commonly recommended minimum of 12, and randomising the cost only made login latency unpredictable -- the per-hash salt already supplies all the randomness BCrypt needs. 10.0.0 fixed it. Raising the default is not a breaking change, because BCrypt encodes the cost inside the hash, so hashes written at 8-11 keep verifying.

#### Enhanced vs. plain BCrypt hashes

The `Enhanced*` methods pre-hash the password with SHA-384 before running BCrypt. That makes them **not interchangeable** with the plain `BCrypt.HashPassword` / `BCrypt.Verify` pair, even though both produce a well-formed `$2a$NN$...` string:

```
EnhancedVerify(pw, EnhancedHashPassword(pw)) == true
EnhancedVerify(pw, HashPassword(pw))         == false
```

Before 10.0.0 that made a user table migrated from plain BCrypt fail every login, indistinguishably from a wrong password: `EnhancedVerify` returned `false`, `Authenticate` threw `LSCoreForbiddenException`, and the `SaltParseException` catch never fired because a plain hash is perfectly well-formed.

`LSCoreAuthUserPassManager.VerifyPassword` now retries a failed `EnhancedVerify` with plain `BCrypt.Verify`. If the retry succeeds the stored hash is from the wrong family, and the manager logs a warning naming the identifier and the fix. The login itself is still rejected unless `LSCoreAuthUserPassConfiguration.AllowLegacyBCryptHashes` is set, which is the escape hatch for migrating an existing table.

Costs of the retry: a failed login where the stored hash is a valid BCrypt hash runs the KDF twice instead of once. Successful logins are unaffected.

The manager takes an optional `ILogger<LSCoreAuthUserPassManager<TEntityIdentifier>>?` as its third constructor parameter (defaulting to `null`, so subclasses that pass only the repository and the configuration still compile). `LSCore.Auth.UserPass.Domain` therefore depends on `Microsoft.Extensions.Logging.Abstractions`.

#### Unusable stored hashes

`Authenticate` used to catch only `SaltParseException`, on the assumption that it is what BCrypt.Net raises for a stored value that is not a hash. It raises three more:

| Stored value | BCrypt.Net throws |
|--------------|-------------------|
| `""` | `ArgumentException` |
| `null` | `ArgumentNullException` |
| `"$2a$"` | `IndexOutOfRangeException` |
| `"$2a$12$"` | `ArgumentOutOfRangeException` |
| whitespace, plaintext, wrong version/cost, non-BCrypt formats | `SaltParseException` |

A user row with a blank or truncated password column therefore surfaced as a server fault instead of a failed login. `VerifyPassword` now short-circuits a null or blank stored hash and catches `SaltParseException or ArgumentException or IndexOutOfRangeException` (`ArgumentNullException` and `ArgumentOutOfRangeException` both derive from `ArgumentException`), so every unusable hash yields `LSCoreForbiddenException`.

Note that a truncated or over-long *body* -- `$2a$12$` followed by the wrong number of base64 characters -- does not throw at all; BCrypt.Net simply returns `false`.

---

## Manager Implementations

### LSCoreAuthRoleManager

```csharp
public bool IsInRole(TAuthEntityIdentifier identifier, params TRole[] role)
{
    if (role == null || role.Length == 0)
        return false;

    var user = userRepository.GetOrDefault(identifier);
    return user != null && role.Contains(user.Role);
}
```

Logic: Look up user, check if user's single role is in the set of allowed roles. Returns `false` if the role list is null or empty, or if the user is not found.

### LSCoreAuthPermissionManager

```csharp
public bool HasPermission(
    TAuthEntityIdentifier identifier,
    bool requireAll,
    params TPermission[] permissions)
```

Logic:
- Returns `false` if `permissions` is null or empty (without touching the repository).
- Looks up user via repository. Returns `false` if not found.
- Iterates through required permissions:
  - `requireAll = false`: Short-circuit returns `true` on first match.
  - `requireAll = true`: Short-circuit returns `false` on first missing permission.
- After loop: Returns the value of `requireAll` (i.e., `true` if all matched, `false` if none matched in "any" mode).

---

## Auth Context Propagation

`LSCoreAuthContextEntity<TEntityIdentifier>` is registered as a **scoped** service. This means:

1. One instance per HTTP request.
2. Populated by the UserPass middleware after JWT validation.
3. Available to all downstream middleware and handlers via DI.
4. The `Type` field distinguishes between `LSCoreAuthEntityType.User` and `LSCoreAuthEntityType.Key`.

`IsAuthenticated` is `true` only once `Type` is non-null and `Identifier` has been assigned a non-null value (assigning `null` resets it). Assignment of the identifier is tracked explicitly rather than inferred from `Identifier != null`, because that check is always true for value-type identifiers such as `long` or `Guid`. `NotAuthenticated` is its negation.

The Key middleware does **not** populate `LSCoreAuthContextEntity`; it only sets `context.User`. Nothing in LSCore ever assigns `LSCoreAuthEntityType.Key`. With Key and UserPass both registered (Key first), a key-authenticated request therefore:

1. passes the UserPass middleware's `BreakOnFailedAuth` check, because `context.User.Identity.IsAuthenticated` is `true`;
2. is *not* written into the auth context, because the authentication type is `"ApiKey"`, not `"AuthenticationTypes.Federation"` -- so `Type` and `Identifier` stay `null` and `IsAuthenticated` is `false`;
3. reaches plain `[LSCoreAuth]` endpoints with an empty auth context (no identifier to attribute the call to);
4. is answered with **401** by the Role and Permission middlewares, because their `Type == Key` bypass is never hit and the auth context is not authenticated.

The bypass works as intended once something sets `Type = LSCoreAuthEntityType.Key`. Today an application has to do that itself, e.g. with a small middleware between `UseLSCoreAuthUserPass<T>()` and the Role/Permission middlewares:

```csharp
app.Use(async (context, next) =>
{
    var authContext = context.RequestServices.GetRequiredService<LSCoreAuthContextEntity<string>>();
    if (context.User.Identity?.AuthenticationType == "ApiKey")
        authContext.Type = LSCoreAuthEntityType.Key;
    await next(context);
});
```

If a request carries both a key and a valid JWT, `UseAuthentication()` (running after the Key middleware) replaces the principal with the JWT one, so the user identity is what downstream code sees. This behavior is pinned by `tests/LSCore.IntegrationTests/KeyAndJwtCompositionTests.cs`.

---

## Entity Type Resolution

`TAuthEntityIdentifier` is a generic type parameter that flows through the entire auth stack. The system uses `TypeDescriptor.GetConverter()` to convert the JWT claim string back to the identifier type:

```csharp
authContextEntity.Identifier = (TAuthEntityIdentifier)
    TypeDescriptor
        .GetConverter(typeof(TAuthEntityIdentifier))
        .ConvertFrom(jwtIdentifier);
```

This supports standard .NET types with built-in type converters: `Guid`, `int`, `long`, `string`, etc. Custom identifier types would need a registered `TypeConverter`.

---

## Error Handling

The auth system uses two exception types from `LSCore.Exceptions`:

| Exception | HTTP Status | When Thrown |
|-----------|-------------|-------------|
| `LSCoreUnauthenticatedException` | 401 Unauthorized | Missing or invalid credentials when `BreakOnFailedAuth` is true. Unauthenticated access to protected endpoints. |
| `LSCoreForbiddenException` | 403 Forbidden | Password mismatch during authentication. Role check failure. Permission check failure. User not found during auth. Refresh token that is invalid, expired, not of type `refresh`, or not the one currently persisted for the entity (rotated or revoked). |

These exceptions are handled by `LSCoreExceptionsHandleMiddleware` (from `LSCore.Exceptions.DependencyInjection`, registered with `app.UseLSCoreExceptionsHandler()`), which must run before the auth middlewares to convert them into HTTP responses; see [Exceptions](Exceptions.md).

Other exceptions the auth packages throw, which are *not* mapped to 4xx:

| Exception | Where | Effect |
|-----------|-------|--------|
| `ArgumentException` | `AddLSCoreAuthUserPass` (short key, blank issuer/audience); `LSCoreAuthPermissionAttribute` constructor (no permissions) | Startup / attribute construction failure |
| `ArgumentOutOfRangeException` | `LSCoreAuthUserPassHelpers.HashPassword` (work factor outside 4-31) | Thrown to the caller |
| `InvalidOperationException` | Key middleware when no `ILSCoreAuthKeyProvider` is registered | 500 |
| `TypeConverter` exceptions | UserPass middleware when `ls:identifier` does not convert | 500 (see [above](#userpass-auth-middleware-lscoreauthuserpassmiddlewaretauthentityidentifier)) |

---

## Service Lifetimes

| Service | Lifetime | Rationale |
|---------|----------|-----------|
| `LSCoreAuthKeyConfiguration` | Singleton | Configuration is immutable after startup |
| `LSCoreAuthUserPassConfiguration` | Singleton | Configuration is immutable after startup |
| `ILSCoreAuthKeyProvider` | Scoped | May depend on per-request services (e.g., DbContext) |
| `LSCoreAuthContextEntity<T>` | Scoped | One auth context per request |
| `ILSCoreAuthUserPassManager<T>` | Scoped | May depend on scoped repositories |
| `ILSCoreAuthUserPassIdentityEntityRepository<T>` | Scoped | Typically wraps a DbContext |
| `ILSCoreAuthRoleManager<T, TRole>` | Scoped | Depends on scoped repository |
| `ILSCoreAuthRoleIdentityEntityRepository<T, TRole>` | Scoped | Typically wraps a DbContext |
| `ILSCoreAuthPermissionManager<T, TPerm>` | Scoped | Depends on scoped repository |
| `ILSCoreAuthPermissionIdentityEntityRepository<T, TPerm>` | Scoped | Typically wraps a DbContext |

`AddLSCoreAuthUserPass` also calls `AddAuthentication().AddJwtBearer(...)` (access-token parameters plus the `OnTokenValidated` token-type check) and `AddAuthorization()`. Unlike Role and Permission, it has no "default manager" overload: the manager type is always passed explicitly, normally `LSCoreAuthUserPassManager<TEntityIdentifier>` or a subclass of it.

---

## How to Add a New Auth Mechanism

Follow the established pattern:

### 1. Create the Contracts project

Create `LSCore.Auth.<Mechanism>.Contracts` with:

- **Entity interface**: Extend `ILSCoreAuthEntity<TEntityIdentifier>` with mechanism-specific properties.
- **Manager interface**: Define the authorization check method.
- **Repository interface**: Define the data access method for looking up entities.
- **Attribute class**: Extend `LSCoreAuthAttribute` with mechanism-specific metadata (e.g., required values).
- **Configuration class** (if needed): Extend `LSCoreAuthConfiguration`.

Reference `LSCore.Auth.Contracts` and `LSCore.Exceptions`.

### 2. Create the Domain project

Create `LSCore.Auth.<Mechanism>.Domain` with:

- **Manager implementation**: Implement the manager interface from Contracts.
- Any helper classes needed for the mechanism.

Reference the Contracts project.

### 3. Create the DependencyInjection project

Create `LSCore.Auth.<Mechanism>.DependencyInjection` with:

- **Extensions class** with:
  - `AddLSCoreAuth<Mechanism>()` extension method on `WebApplicationBuilder` that registers all services.
  - `UseLSCoreAuth<Mechanism>()` extension method on `WebApplication` that adds the middleware.
- **Middleware class** that:
  - Checks for the mechanism's attribute on the endpoint metadata.
  - Skips requests without the attribute.
  - Bypasses Key-authenticated requests (if this is an authorization mechanism).
  - Retrieves `LSCoreAuthContextEntity` and checks authentication status.
  - Calls the manager to perform the authorization check.
  - Throws `LSCoreUnauthenticatedException` or `LSCoreForbiddenException` on failure.

Reference the Contracts project, Domain project, and `Microsoft.AspNetCore.App` framework reference.

### 4. Follow these conventions

- Use generic type parameters consistently: `TAuthEntityIdentifier` for the entity ID type, `TRole`/`TPermission`/etc. for the mechanism-specific enum.
- Register services as **scoped** (except configuration, which is singleton).
- Throw `LSCoreUnauthenticatedException` for 401 scenarios, `LSCoreForbiddenException` for 403.
- Bypass Key-authenticated requests in authorization middlewares.
- Use endpoint metadata (`context.GetEndpoint()?.Metadata.GetMetadata<TAttribute>()`) to detect attributes.
- Provide both a "default manager" overload and a "custom manager" overload in the DI extensions (as Role and Permission do).

### 5. Package metadata and registration

Each new project is a new published package. Follow [Contributing: How to Add a New Module](Contributing.md#how-to-add-a-new-module)
for the `.csproj` metadata (`net10.0`, the shared version, `RepositoryUrl`, `LICENSE`/`README.md`
from `src/`, and a `<Description>`, which is what marks a project as publishable), the
`LSCore.Build` reference, the pack job in `.github/workflows/pack-and-publish-nuget.yml`, and the
architecture-test registration (`ApprovedApi/*.verified.txt` snapshot, `DependencyContractTests`
table).

---

## Backward Compatibility Notes

### Key Auth: ValidKeys

The `LSCoreAuthKeyConfiguration.ValidKeys` property and the non-generic `AddLSCoreAuthKey(configuration)` overload are marked `[Obsolete]`. They exist for backward compatibility with code that passed API keys via configuration rather than implementing `ILSCoreAuthKeyProvider`.

When `ValidKeys` is set, the middleware checks it *instead of* calling the provider. The obsolete registration path registers the internal `DummyLSCoreAuthKeyProvider`, which always returns `false`, so if `ValidKeys` is left `null` on that path every key is rejected. The supported overloads are `AddLSCoreAuthKey<TProvider>()` (default configuration) and `AddLSCoreAuthKey<TProvider>(configuration)`. The `Sample.AuthKey.Api` and `AuthCombined` samples still use the obsolete path.

### Authentication Type String

The UserPass middleware checks for `AuthenticationType: "AuthenticationTypes.Federation"`. This is the default `ClaimsIdentity` authentication type the Microsoft.IdentityModel token handlers assign when `TokenValidationParameters.AuthenticationType` is not set (LSCore does not set it). If that default changes in a future IdentityModel version, or a consumer sets `AuthenticationType` on the bearer options, the auth context silently stops being populated.
