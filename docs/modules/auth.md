# Auth

How the four LSCore auth mechanisms (Key, UserPass, Role, Permission) run as middlewares,
how they share the auth context, and what composing them actually does. JWT issuing,
refresh and password hashing for UserPass are in [UserPass tokens](auth-userpass-tokens.md).

**Packages:** `LSCore.Auth.Contracts` (shared base attribute, base configuration, auth context,
`LSCoreJwt`, claim constants) plus `Contracts` / `Domain` / `DependencyInjection` packages for each
mechanism under `src/LSCore.Auth/`, 12 in total. Key has no Domain project, and
`LSCore.Auth.UserPass.DependencyInjection` does not reference `LSCore.Auth.UserPass.Domain`; see
[Architecture overview](../architecture/overview.md) for the graph. The practical consequence of
the latter: a consumer passing `LSCoreAuthUserPassManager<T>` to `AddLSCoreAuthUserPass` must
reference the Domain package itself.

`LSCore.Auth.Contracts` has a `FrameworkReference` on `Microsoft.AspNetCore.App` because
`LSCoreAuthConfiguration` (which carries `AuthAll` and `BreakOnFailedAuth`) derives from
`AuthenticationSchemeOptions`.

## Pipeline

Typical order, and what each `Use…()` adds:

| Step | Registered by | Gate ("should verify") |
|---|---|---|
| `LSCoreExceptionsHandleMiddleware` | `UseLSCoreExceptionsHandler()` | n/a; must be first, see [Exceptions](exceptions.md#registration) |
| `LSCoreAuthKeyMiddleware` | `UseLSCoreAuthKey()` | `AuthAll` or endpoint has `LSCoreAuthAttribute` |
| ASP.NET Core `AuthenticationMiddleware` | `UseLSCoreAuthUserPass<T>()` calls `app.UseAuthentication()` | JWT bearer handler |
| `LSCoreAuthUserPassMiddleware<T>` | `UseLSCoreAuthUserPass<T>()` | `AuthAll` or endpoint has `LSCoreAuthAttribute` |
| `LSCoreAuthRoleMiddleware<T, TRole>` | `UseLSCoreAuthRole<T, TRole>()` | endpoint has `LSCoreAuthRoleAttribute<TRole>` |
| `LSCoreAuthPermissionMiddleware<T, TPermission>` | `UseLSCoreAuthPermission<T, TPermission>()` | endpoint has `LSCoreAuthPermissionAttribute<TPermission>` |

Every gate reads the matched endpoint, so all four middlewares must run after routing.
`WebApplication` adds `UseRouting()` implicitly at the start, but an explicit `UseRouting()`
placed after them leaves `GetEndpoint()` `null` (see [Known warts](#known-warts)).

`LSCoreAuthRoleAttribute<TRole>` and `LSCoreAuthPermissionAttribute<TPermission>` derive from
`LSCoreAuthAttribute`, so an endpoint carrying only a role or permission attribute also triggers
the Key and UserPass gates.

### Key middleware

```
already authenticated (context.User.Identity.IsAuthenticated)?  -> next
not "should verify"?                                            -> next
X-LS-Key header missing / empty / whitespace?
    BreakOnFailedAuth  -> throw LSCoreUnauthenticatedException
    otherwise          -> next
ValidKeys != null (obsolete path)?  -> check the HashSet
otherwise -> resolve ILSCoreAuthKeyProvider from context.RequestServices
             (none registered -> InvalidOperationException naming AddLSCoreAuthKey<T>())
             -> IsValidKey(key)
valid   -> context.User = new ClaimsPrincipal(new ClaimsIdentity("ApiKey"))
invalid -> BreakOnFailedAuth ? throw LSCoreUnauthenticatedException : leave principal as is
-> next
```

The non-null authentication type `"ApiKey"` is what makes `IsAuthenticated` true. The provider
is scoped and resolved per request, not injected into the middleware constructor. The header
name is the constant `LSCoreAuthKeyHeaders.KeyCustomHeader` (`"X-LS-Key"`).

**Obsolete `ValidKeys` path.** `LSCoreAuthKeyConfiguration.ValidKeys` and the non-generic
`AddLSCoreAuthKey(configuration)` are `[Obsolete]`, kept for code that listed keys in
configuration. When `ValidKeys` is set the middleware checks it *instead of* the provider. That
overload registers the internal `DummyLSCoreAuthKeyProvider`, which always returns `false`, so
with `ValidKeys` left `null` every key is rejected. The supported overloads are
`AddLSCoreAuthKey<TProvider>()` and `AddLSCoreAuthKey<TProvider>(configuration)`. The
`Sample.AuthKey.Api` and `AuthCombined` samples still use the obsolete path.

### UserPass middleware

`UseLSCoreAuthUserPass<T>()` calls `UseAuthentication()` itself, so this middleware always runs
after the JWT bearer handler has validated the token and set `context.User`. Consumers should
not call `UseAuthentication()` again.

```
BreakOnFailedAuth && should verify && !User.Identity.IsAuthenticated
    -> throw LSCoreUnauthenticatedException
authContext = GetRequiredService<LSCoreAuthContextEntity<T>>()
identity authenticated with type "AuthenticationTypes.Federation"?
    read claim LSCoreAuthClaims.Identifier ("ls:identifier")
        missing / blank -> leave auth context empty
        otherwise -> Identifier = TypeDescriptor.GetConverter(typeof(T)).ConvertFrom(claim)
                     Type = LSCoreAuthEntityType.User
-> next
```

`"AuthenticationTypes.Federation"` is the default `ClaimsIdentity` authentication type the
Microsoft.IdentityModel token handlers assign when `TokenValidationParameters.AuthenticationType`
is not set, and LSCore does not set it. The middleware does not check `ls:token_type`; refresh
tokens are already rejected by the bearer handler (see
[Token validation](auth-userpass-tokens.md#token-validation)).

Identifier conversion uses `TypeDescriptor`, so `Guid`, `int`, `long`, `string` and other types
with a built-in `TypeConverter` work; a custom identifier type needs a registered
`TypeConverter`.

### Role and Permission middlewares

Both have the same shape:

```
endpoint has no attribute of the exact closed type?  -> next
authContext = GetRequiredService<LSCoreAuthContextEntity<T>>()
authContext.Type == LSCoreAuthEntityType.Key?        -> next (bypass)
!authContext.IsAuthenticated?                        -> throw LSCoreUnauthenticatedException
roleManager.IsInRole(identifier, attribute.Roles)
  / permissionManager.HasPermission(identifier, attribute.RequireAll, attribute.Permissions)
    false -> throw LSCoreForbiddenException
-> next
```

The attribute is read with `GetMetadata<T>()`, which returns only the closest attribute of that
exact closed generic type: an attribute declared with a different enum than the middleware's
`TRole`/`TPermission` is ignored, and an action-level attribute replaces (does not combine with)
a controller-level one.

`LSCoreAuthContextEntity<T>` is registered only by `AddLSCoreAuthUserPass`, so Role and
Permission require UserPass to be registered too; otherwise `GetRequiredService` throws on the
first guarded request.

Default managers (`LSCoreAuthRoleManager`, `LSCoreAuthPermissionManager`, used by the
`AddLSCoreAuthRole` / `AddLSCoreAuthPermission` overloads that take only a repository type):

- `IsInRole(identifier, params TRole[] role)`: `false` for a null or empty role list or an
  unknown user; otherwise whether the user's single `Role` is in the list.
- `HasPermission(identifier, requireAll, params TPermission[] permissions)`: `false` for a null
  or empty list (without touching the repository), an unknown user, or a user whose
  `Permissions` collection is `null`. Otherwise it iterates the
  required permissions against the user's `Permissions`: with `requireAll = false` it returns
  `true` on the first match, with `requireAll = true` it returns `false` on the first miss, and
  after the loop it returns `requireAll`.

Attribute constructors: `LSCoreAuthPermissionAttribute<TPermission>(params TPermission[])` and
`(bool requireAll, params TPermission[])`, `RequireAll` defaulting to `true`; an empty list throws
`ArgumentException` at attribute construction. `LSCoreAuthRoleAttribute<TRole>(params TRole[])`
has no such guard (see [Known warts](#known-warts)).

## Auth context

`LSCoreAuthContextEntity<TEntityIdentifier>` is **scoped**: one per request, populated by the
UserPass middleware, read by Role/Permission and by application code. `Type` distinguishes
`LSCoreAuthEntityType.User` from `LSCoreAuthEntityType.Key`.

`IsAuthenticated` is true only once `Type` is non-null **and** `Identifier` has been assigned a
non-null value (assigning `null` resets it). Assignment is tracked explicitly rather than
inferred from `Identifier != null`, which is always true for value-type identifiers such as
`long` or `Guid`. `NotAuthenticated` is its negation.

### Composing Key and UserPass

The Key middleware sets only `context.User`; it never populates `LSCoreAuthContextEntity`, and
nothing in LSCore assigns `LSCoreAuthEntityType.Key`. With both registered (Key first):

- **A JWT-only request** reaches the Key middleware before `UseAuthentication()` has read the
  bearer token, so it looks unauthenticated and is rejected if the key configuration has
  `BreakOnFailedAuth = true`. That is why the `AuthCombined` sample sets it to `false`. (Calling
  `app.UseAuthentication()` before `UseLSCoreAuthKey()` also works: the Key middleware then sees
  the JWT principal and skips itself.)
- **A key-only request** passes UserPass's `BreakOnFailedAuth` check (the principal is
  authenticated) but is not written into the auth context, because its authentication type is
  `"ApiKey"`. Plain `[LSCoreAuth]` endpoints run with an empty auth context, and Role/Permission
  answer it with `LSCoreUnauthenticatedException`, because their `Type == Key` bypass is never
  reached.
- **A request with both** ends up with the JWT principal: `UseAuthentication()`, running after the
  Key middleware, replaces it. Pinned by `tests/LSCore.IntegrationTests/KeyAndJwtCompositionTests.cs`.

The bypass works once something sets `Type = LSCoreAuthEntityType.Key`. Today the application
has to do that itself, for example with a middleware between `UseLSCoreAuthUserPass<T>()` and
the Role/Permission middlewares:

```csharp
app.Use(async (context, next) =>
{
    var authContext = context.RequestServices.GetRequiredService<LSCoreAuthContextEntity<string>>();
    if (context.User.Identity?.AuthenticationType == "ApiKey")
        authContext.Type = LSCoreAuthEntityType.Key;
    await next(context);
});
```

## Errors

Status codes for the LSCore exceptions are defined in [Exceptions](exceptions.md#status-mapping).

| Exception | Thrown when |
|---|---|
| `LSCoreUnauthenticatedException` | Key/UserPass: missing or invalid credentials with `BreakOnFailedAuth`; Role/Permission: auth context not authenticated |
| `LSCoreForbiddenException` | Role/Permission check fails; every `Authenticate`/`Refresh` failure (see [UserPass tokens](auth-userpass-tokens.md)) |
| `ArgumentException` | `AddLSCoreAuthUserPass` with an invalid configuration; `LSCoreAuthPermissionAttribute` with no permissions |
| `ArgumentOutOfRangeException` | `LSCoreAuthUserPassHelpers.HashPassword` with a work factor outside 4-31 |
| `InvalidOperationException` | Key middleware with no `ILSCoreAuthKeyProvider` registered (unmapped, so 500) |
| `TypeConverter` exceptions | UserPass middleware when `ls:identifier` does not convert (unmapped, so 500) |

## Service lifetimes

| Service | Lifetime |
|---|---|
| `LSCoreAuthKeyConfiguration`, `LSCoreAuthUserPassConfiguration` | Singleton |
| `ILSCoreAuthKeyProvider` | Scoped |
| `LSCoreAuthContextEntity<T>` | Scoped |
| `ILSCoreAuthUserPassManager<T>`, `ILSCoreAuthUserPassIdentityEntityRepository<T>` | Scoped |
| `ILSCoreAuthRoleManager<T, TRole>`, `ILSCoreAuthRoleIdentityEntityRepository<T, TRole>` | Scoped |
| `ILSCoreAuthPermissionManager<T, TPerm>`, `ILSCoreAuthPermissionIdentityEntityRepository<T, TPerm>` | Scoped |

Configuration is immutable after startup; everything else may depend on per-request services
such as a `DbContext`. `AddLSCoreAuthUserPass` additionally calls
`AddAuthentication().AddJwtBearer(...)` and `AddAuthorization()`. Unlike Role and Permission it
has no default-manager overload: the manager type is always passed explicitly.

## Adding an auth mechanism

Follow [Adding a module](../contributing/adding-a-module.md) for the project, packaging, pack-job
and architecture-test checklist. Auth-specific conventions:

- **Contracts** (`LSCore.Auth.<Mechanism>.Contracts`, referencing `LSCore.Auth.Contracts` and
  `LSCore.Exceptions`): an entity interface extending `ILSCoreAuthEntity<TEntityIdentifier>`, a
  manager interface, a repository interface, an attribute deriving from `LSCoreAuthAttribute`,
  and, if needed, a configuration deriving from `LSCoreAuthConfiguration`.
- **Domain**: the default manager implementation.
- **DependencyInjection**: `AddLSCoreAuth<Mechanism>()` on `WebApplicationBuilder` with both a
  default-manager and a custom-manager overload (as Role and Permission have), and
  `UseLSCoreAuth<Mechanism>()` on `WebApplication`.
- The middleware detects its attribute with `context.GetEndpoint()?.Metadata.GetMetadata<TAttribute>()`,
  skips endpoints without it, bypasses `Type == Key` (for an authorization mechanism), checks
  `LSCoreAuthContextEntity`, and throws `LSCoreUnauthenticatedException` /
  `LSCoreForbiddenException`.
- Generic parameters are named `TAuthEntityIdentifier` plus `TRole` / `TPermission` / etc.;
  services are scoped, configuration singleton.

## Known warts

- **Routing order fails open.** If `UseRouting()` is called explicitly after the auth
  middlewares, `GetEndpoint()` is `null`, `[LSCoreAuth]` is invisible and, unless `AuthAll` is
  set, every request passes unchecked with no error. Pinned by
  `AuthKeyGatingTests.Invoke_leaves_an_attributed_endpoint_unguarded_when_registered_before_routing`.
- **The Key bypass in Role/Permission is unreachable out of the box**, because nothing assigns
  `LSCoreAuthEntityType.Key`; key-authenticated requests to role/permission endpoints get
  `LSCoreUnauthenticatedException` (see [Composing Key and UserPass](#composing-key-and-userpass)).
- **Unconvertible identifier claim is a 500.** A claim that does not convert to
  `TAuthEntityIdentifier` (e.g. a token minted for a `string` identifier read as `long`), or an
  identifier type with no `TypeConverter`, throws out of the UserPass middleware. Pinned by
  `tests/LSCore.Auth.UserPass.Tests/MiddlewareTests.cs`.
- **Null-returning converter is silent.** A converter returning `null` sets `Identifier = null`
  and `Type = User`: the auth context stays unauthenticated while the bearer handler considers the
  request authenticated, and nothing is logged. Pinned by the same tests.
- **Authentication type string is an IdentityModel default.** If that default changes, or a
  consumer sets `AuthenticationType` on the bearer options, the auth context silently stops being
  populated.
- **Empty role list is a permanent 403.** `LSCoreAuthRoleAttribute<TRole>()` with no roles
  constructs fine, but `IsInRole` returns `false` for an empty list, so the endpoint always
  answers 403.
- **Obsolete Key registration rejects everything** when `ValidKeys` is `null`, because of the
  always-`false` `DummyLSCoreAuthKeyProvider`.
