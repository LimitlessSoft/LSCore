# UserPass tokens and passwords

How `LSCore.Auth.UserPass` issues, validates, refreshes and revokes JWTs, and how it hashes and
verifies passwords. The middleware side of UserPass and how it composes with the other auth
mechanisms are in [Auth](auth.md).

Everything here lives in `LSCoreAuthUserPassManager<TEntityIdentifier>` and
`LSCoreAuthUserPassHelpers` (`LSCore.Auth.UserPass.Domain`), `LSCoreAuthUserPassTokenValidation`
and `LSCoreAuthUserPassConfiguration` (`LSCore.Auth.UserPass.Contracts`), and
`Extensions.AddLSCoreAuthUserPass` (`LSCore.Auth.UserPass.DependencyInjection`).

## Token types

> This is the layout **10.0.0** issues. Earlier versions minted access and refresh tokens
> through one identical code path, which made a refresh token a fully valid bearer credential
> for its whole 7-day lifetime ([#172](https://github.com/LimitlessSoft/LSCore/issues/172)).
> Tokens issued by earlier versions are rejected by 10.0.0.

Both tokens are signed with the same key, so two things tell them apart:

| | Access token | Refresh token |
|---|---|---|
| `ls:token_type` claim | `access` | `refresh` |
| `aud` | `Audience` | `RefreshAudience` (`{Audience}:refresh`) |
| Lifetime | `AccessTokenExpirationMinutes` (default 30) | `RefreshTokenExpirationDays` (default 7) |
| Accepted as a bearer credential | yes | **no** |
| Accepted by `Refresh()` | no | yes |

The claim names and values are constants in `LSCore.Auth.Contracts.Constants`:
`LSCoreAuthClaims.Identifier` (`ls:identifier`), `LSCoreAuthClaims.TokenType` (`ls:token_type`),
`LSCoreAuthTokenTypes.Access` / `.Refresh`.

## Configuration validated at startup

`AddLSCoreAuthUserPass` validates the configuration before registering anything and throws
`ArgumentException` if:

- `SecurityKey` is shorter than `LSCoreAuthUserPassConfiguration.MinSecurityKeyBytes` (16 UTF-8
  bytes, the HS256 minimum). Without this check the mistake would only surface as an opaque
  `IDX10653` on the first login.
- `Issuer` or `Audience` is null, empty or whitespace.

## Token creation

The manager's public surface (`ILSCoreAuthUserPassManager<TEntityIdentifier>`) is `Authenticate`,
`Refresh` and `RevokeRefreshToken`. Minting goes through two private methods:

- `GenerateJwt(identifier, tokenType, audience, expirationInterval)`: HMAC-SHA256 over a
  `SymmetricSecurityKey` from `SecurityKey`; claims `sub` (`identifier.ToString()`), `jti`
  (`Guid.NewGuid()`), `ls:identifier` and `ls:token_type`; `Issuer` from configuration, audience
  per token type; expiry `DateTime.Now.Add(expirationInterval)` (see [Known warts](#known-warts));
  serialized with `JwtSecurityTokenHandler.WriteToken()`.
- `IssueTokens(identifier)`: the only place a pair is minted. Generates the access token, then
  the refresh token, persists the refresh token through
  `repository.SetRefreshToken(identifier, refreshToken)`, and returns the `LSCoreJwt`. Both
  `Authenticate` and `Refresh` end here, so **every issued pair rotates the persisted refresh
  token**.

## Token validation

`LSCoreAuthUserPassTokenValidation` builds the `TokenValidationParameters` for both paths so
the bearer handler and the refresh flow cannot drift apart:

| Factory | Used by | `ValidAudience` |
|---|---|---|
| `CreateAccessTokenParameters(configuration)` | `AddJwtBearer()` in `AddLSCoreAuthUserPass` | `Audience` |
| `CreateRefreshTokenParameters(configuration)` | `LSCoreAuthUserPassManager.Refresh` | `RefreshAudience` |

Otherwise identical: `ValidIssuer` and `IssuerSigningKey` from configuration,
`ClockSkew = TokenSkew` (default 5 minutes), and `RequireExpirationTime`, `ValidateIssuer`,
`ValidateAudience`, `ValidateLifetime`, `ValidateIssuerSigningKey` all `true`.

On top of that, `AddLSCoreAuthUserPass` installs a `JwtBearerEvents.OnTokenValidated` handler
that calls `context.Fail(...)` unless `ls:token_type` is exactly `access`. A refresh token
presented as a bearer token is therefore rejected twice over, and either layer alone suffices:

- **Audience**: the refresh audience is not the API audience. This holds even for a bearer
  handler a consumer configured themselves from `configuration.Audience`.
- **Token type claim**: anything not typed `access` fails, including pre-10.0.0 tokens, which
  carry no `ls:token_type` at all.

## Authenticate

```
Authenticate(identifier, password)
    repository.GetOrDefault(identifier) is null    -> throw LSCoreForbiddenException
    VerifyPassword(identifier, password, entity.Password) fails
                                                   -> throw LSCoreForbiddenException
    IssueTokens(entity.Identifier)
```

`VerifyPassword` is described under [Password verification](#password-verification).

## Refresh

```
Refresh(refreshToken)
    ValidateToken(refreshToken, CreateRefreshTokenParameters(config))
        SecurityTokenException / ArgumentException -> throw LSCoreForbiddenException
    ls:token_type != "refresh"                     -> throw LSCoreForbiddenException
    ls:identifier missing or not convertible (TypeDescriptor)
                                                   -> throw LSCoreForbiddenException
    repository.GetOrDefault(identifier) is null    -> throw LSCoreForbiddenException
    entity.RefreshToken != presented token
      (CryptographicOperations.FixedTimeEquals)    -> throw LSCoreForbiddenException
    IssueTokens(entity.Identifier)                 -- rotates the persisted token
```

The comparison with the persisted value is what gives rotation and revocation their teeth: a
refresh token that was already exchanged no longer matches, so replaying it fails. It also
means an implementation of `SetRefreshToken` that discards the value makes every `Refresh` fail,
by design.

## Revocation

`RevokeRefreshToken(identifier)` calls `repository.SetRefreshToken(identifier, null)`, which is
why `SetRefreshToken` takes a `string?`. A `null` persisted value never matches, so `Refresh`
fails until the entity authenticates with credentials again. There is no token blacklist:
access tokens already handed out stay valid until they expire, so
`AccessTokenExpirationMinutes` bounds the window after a revocation.

## Password hashing

`LSCoreAuthUserPassHelpers.HashPassword(string rawPassword, int workFactor = 12)` uses BCrypt.Net's
**enhanced** hashing. The default is `LSCoreAuthUserPassConfiguration.DefaultPasswordHashWorkFactor`
(12); an overload taking the configuration uses its `PasswordHashWorkFactor`. A work factor
outside `MinPasswordHashWorkFactor`-`MaxPasswordHashWorkFactor` (4-31) throws
`ArgumentOutOfRangeException`.

Up to and including 9.1.5 the work factor was `Random.Shared.Next(8, 12)`: below the commonly
recommended minimum of 12, and randomising the cost only made login latency unpredictable (the
per-hash salt already supplies the randomness). 10.0.0 fixed it. Raising the default is not
breaking, because BCrypt encodes the cost in the hash, so hashes written at 8-11 keep verifying.

## Password verification

`VerifyPassword` (private to the manager) handles two problems: hashes from the wrong BCrypt
family, and stored values that are not usable hashes at all.

```
stored hash null / blank             -> fail
EnhancedVerify(password, hash)       true  -> success
BCrypt.Verify(password, hash)        false -> fail
  (legacy retry)                     true  -> log warning; success only if
                                              AllowLegacyBCryptHashes, else fail
SaltParseException / ArgumentException / IndexOutOfRangeException -> fail
```

Every failure surfaces from `Authenticate` as `LSCoreForbiddenException`.

**Enhanced vs. plain BCrypt.** The `Enhanced*` methods pre-hash the password with SHA-384, so
they are not interchangeable with plain `BCrypt.HashPassword` / `BCrypt.Verify` even though both
produce a well-formed `$2a$NN$...` string (`EnhancedVerify(pw, HashPassword(pw)) == false`).
Before 10.0.0 a user table migrated from plain BCrypt failed every login, indistinguishably from
a wrong password. The legacy retry now detects that case and logs a warning naming the identifier
and the fix; `AllowLegacyBCryptHashes` is the escape hatch for migrating such a table. Cost: a
failed login against a valid BCrypt hash runs the KDF twice. Successful logins are unaffected.

The warning goes through an optional third constructor parameter,
`ILogger<LSCoreAuthUserPassManager<TEntityIdentifier>>? logger = null`, so subclasses passing only
the repository and configuration still compile. This is why `LSCore.Auth.UserPass.Domain`
depends on `Microsoft.Extensions.Logging.Abstractions`.

**Unusable stored hashes.** BCrypt.Net throws more than `SaltParseException` for a value that is
not a hash:

| Stored value | BCrypt.Net throws |
|---|---|
| `""` | `ArgumentException` |
| `null` | `ArgumentNullException` |
| `"$2a$"` | `IndexOutOfRangeException` |
| `"$2a$12$"` | `ArgumentOutOfRangeException` |
| whitespace, plaintext, wrong version/cost, non-BCrypt formats | `SaltParseException` |

`Authenticate` used to catch only `SaltParseException`, so a blank or truncated password column
surfaced as a server fault. The null/blank short-circuit plus the catch of
`SaltParseException or ArgumentException or IndexOutOfRangeException` (`ArgumentNullException`
and `ArgumentOutOfRangeException` derive from `ArgumentException`) turn every unusable hash into a
failed login. A truncated or over-long *body* (`$2a$12$` followed by the wrong number of base64
characters) does not throw at all; BCrypt.Net returns `false`.

## Known warts

- **Token lifetime drifts across DST.** Expiry is computed from local time
  (`DateTime.Now.Add(...)`) and `JwtSecurityToken` converts it with `ToUniversalTime()` using the
  offset in force at the *expiry* instant, so a lifetime spanning a daylight-saving transition is
  an hour longer or shorter than configured. Pinned by
  `TokenLifetimeTests.Token_lifetime_drifts_by_the_change_in_local_utc_offset`.
- **Revocation does not reach access tokens.** No blacklist; see [Revocation](#revocation).
- **Legacy hashes cost a second KDF run** on failed logins; see
  [Password verification](#password-verification).
