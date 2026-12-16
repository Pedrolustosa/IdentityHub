# Authentication

[← Back to the README](../README.md)

Sign-in, password reset, two-factor authentication, sessions and API keys.

- [Authentication and password reset](#authentication-and-password-reset)
  - [Password reset](#password-reset)
- [Two-factor authentication](#two-factor-authentication)
- [Sessions](#sessions)
  - [Session revocation](#session-revocation)
- [Armazenamento de tokens no cliente](#armazenamento-de-tokens-no-cliente)
- [API keys](#api-keys)

## Authentication and password reset

Users register with email and password and sign in to receive a short-lived JWT access token (15 minutes by default) and a refresh token. Refresh tokens rotate on every use. The server stores only the SHA-256 hash of each refresh token (`TokenHash`); the plaintext value is returned once in the HTTP response and is never persisted, logged or audited.

Re-presenting a refresh token that was already rotated is treated as possible theft:

- Within `Auth:RefreshTokenReuseGraceSeconds` (default `10`, range `0`–`60`; `0` disables the grace window), the API assumes a lost response or concurrent tab and issues a new pair from the current tip of the same session.
- Outside that window the whole session is revoked, the session cache is invalidated, an audit entry `RefreshTokenReuseDetected` is written, and the response is `401` with `code = refresh_token_reused`. Other sessions of the same user stay valid.

Trade-off: inside the grace window, anyone who still holds a just-rotated token can obtain one more renewal; outside it, reuse ends the session.

| Endpoint | Purpose |
|---|---|
| `GET /api/auth/registration-roles` | Roles that can be chosen when registering |
| `POST /api/auth/register` | Creates an account. Without `role`, the account gets `User`; a role outside the allowed list returns `403` with the code `role_not_allowed` |
| `POST /api/auth/login` | Signs in; may ask for a 2FA code (see [Two-factor authentication](#two-factor-authentication)) |
| `POST /api/auth/login/two-factor` | Second login step with an app or recovery code |
| `POST /api/auth/refresh-token` | Exchanges a refresh token for new tokens (the old one stops working) |
| `POST /api/auth/logout` | Ends the current session |
| `POST /api/auth/change-password` | Changes the password of the signed-in user (JWT only) and ends all of their sessions |
| `POST /api/auth/forgot-password` | Sends a reset link |
| `POST /api/auth/reset-password` | Sets a new password with the token from the link |

The roles allowed at registration come from `Registration:SelfAssignableRoles` (default: only `User`). `Admin` can never be in that list; it is granted only by another Admin.

After 5 wrong passwords in a row the account is locked for 15 minutes. The response is the same `401` for an unknown email, a wrong password and a locked account, so it does not reveal which one happened.

Wrong current passwords and 2FA codes on signed-in routes (`change-password`, `two-factor/disable`, `two-factor/enable`, `two-factor/recovery-codes`) use the same failure counter as login. A stolen session can therefore lock the owner out of password login for those 15 minutes; that is accepted, and it already applied to failed login attempts.

### Password reset

On the login screen, **Forgot password?** asks for the email and sends a link to the **Reset password** screen, where the user chooses a new password.

- `forgot-password` always returns the same message, whether or not the email is registered, so it cannot be used to find accounts. Attempts with an unknown email are still recorded in the audit log.
- A successful reset ends every session of the user.
- `forgot-password` and `reset-password` are limited to 5 requests per minute per IP.

In Development (`Email:Provider = Log`) the reset link is not emailed: it is written to the API console log. Outside Development the link is never logged, and the API only starts with `Email:Provider = Smtp`.

To send real emails, set `Email:Provider` to `Smtp` and fill in `Host`, `Port`, `UseSsl`, `FromAddress` and `FromName` in the `Email` section. Provide the SMTP username and password with user-secrets:

```bash
cd IdentityHubServer
dotnet user-secrets set "Email:Username" "<username>" --project src/IdentityHub.Api
dotnet user-secrets set "Email:Password" "<password>" --project src/IdentityHub.Api
```

or with the environment variables `Email__Username` and `Email__Password`.

## Two-factor authentication

Users can protect their account with a time-based code (TOTP) from an authenticator app such as Google Authenticator, Microsoft Authenticator or Authy.

To enable it, open **Profile → Security**, click "Enable 2FA", scan the QR code (or type the key manually) and confirm with a 6-digit code. Eight recovery codes are then shown **only once**. Copy or download them before closing. Each recovery code works a single time.

Login with 2FA has two steps:

1. `POST /api/auth/login` with email and password. If 2FA is on, the response is `{ "requiresTwoFactor": true, "challengeToken": "..." }` and no session is created. The challenge is valid for 5 minutes and cannot be used to call any other endpoint.
2. `POST /api/auth/login/two-factor` with the `challengeToken` and either `code` (6 digits) or `recoveryCode`. On success it returns the usual tokens.

Without 2FA, `login` returns `{ "requiresTwoFactor": false, "auth": { ... } }`.

Wrong codes count as failed attempts. After 5 in a row the account is temporarily locked (15 minutes, code `two_factor_locked_out`). A deactivated account stays blocked even with a valid code. `login/two-factor`, `two-factor/enable` and `two-factor/recovery-codes` share a limit of 5 requests per minute per IP. Routes that check the current password (`change-password`, `two-factor/disable`) use the change-password limit (5 per 15 minutes per user).

Endpoints for the signed-in user (`/api/two-factor`):

| Endpoint | Purpose |
|---|---|
| `GET status` | Whether 2FA is on and how many recovery codes are left |
| `POST setup` | Creates a new key and returns it with the `otpauth://` URI (409 `two_factor_already_enabled` if it is already on) |
| `POST enable` | Confirms a code and returns the recovery codes |
| `POST disable` | Requires the current password and an app or recovery code |
| `POST recovery-codes` | Requires an app code and returns 8 new codes; the old ones stop working |

Enabling, disabling or regenerating codes ends your other sessions. Keys, URIs and recovery codes are never written to the logs or the audit log.

The name shown in the authenticator app comes from `TwoFactor:Issuer` (default `IdentityHub`).

## Sessions

Each login starts a session, so users can see where they are signed in and sign out remotely. The refresh tokens issued for a session share one session id, which stays the same across token rotation, and the access token carries it in the `sid` claim. Logging out ends the whole session.

| Endpoint | Purpose |
|---|---|
| `GET /api/sessions` | Active sessions of the signed-in user (device, IP, login time, last use), current one first |
| `DELETE /api/sessions/{sessionId}` | Ends one of your sessions (404 if it is not yours or does not exist) |
| `DELETE /api/sessions/others` | Ends every session except the current one |

Ending a session revokes its refresh tokens and makes the API refuse its access token from the next request on.

### Session revocation

A JWT is valid until it expires unless something checks it. IdentityHub checks every request signed in with a JWT, so access ends as soon as one of these happens:

| What happens | Effect |
|---|---|
| Logout, or ending a session on the **Sessions** page | That session ends |
| Ending all other sessions, or enabling 2FA | The other sessions end |
| Disabling 2FA or regenerating the recovery codes | The other sessions end and the current one renews its token |
| Changing the password (`POST /api/auth/change-password`) or resetting it | Every API session ends; the IdP cookie is rejected; OpenIddict tokens and authorizations for that user are revoked |
| Deactivating the user | Every API session ends; the IdP cookie is rejected; OpenIddict tokens and authorizations for that user are revoked |
| Emergency revoke-all sessions | Every API session ends (optional keep current); IdP cookies rejected via `tv`; OpenIddict tokens revoked for all users |
| Assigning or removing a role | The user's API sessions renew their tokens, with the new roles; the IdP cookie is rejected via `tv`; app OIDC tokens are **not** revoked |

### Provider session and relying-party tokens

The `IdentityHub.Idp` cookie stores the user id, sign-in time and the token version claim `tv`. It is validated centrally on every cookie use. Relying-party access tokens are JWTs valid until expiry (`Oidc:AccessTokenLifetimeMinutes`, default 15) unless the app uses introspection. Client logout also calls `DELETE /api/oidc/session` to clear the IdP cookie.
| Renaming or deleting a role, or changing its permissions | The same, for every member of the role |
| Temporary access approved, revoked or expired | The same, for the user who requested it |

**How it works**

- Each user has a version number, stored in the database and copied to the `tv` claim of the access token. The changes above that affect the password, the account status, 2FA or the roles increase it in the same transaction, so every older token becomes outdated.
- On each request the API compares the token with the current state: the user is active, `tv` is the current version and the session in `sid` still has a valid refresh token.
- That state is kept in memory for `SessionValidation:CacheSeconds` (15 by default) and discarded as soon as one of the events above happens. The usual cost is one memory lookup per request and at most one query per session every `CacheSeconds`.

| Response | Code | What the client does |
|---|---|---|
| `401` | `token_outdated` | Renews the token once and repeats the request. If the session has also ended, the renewal fails and the user signs in again |
| `401` | `session_revoked` | Goes to the sign-in page, without trying to renew |
| `503` | `session_validation_unavailable` | Keeps the session and shows a temporary error. The state could not be read, so the request is refused |

The client app already handles the three. Both `401` responses carry `WWW-Authenticate: Bearer error="invalid_token"`. Rejections are [audited](administration.md#audit-log) as `TokenRejected`, at most once per session every 5 minutes.

| Setting (`SessionValidation`) | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | Turns the check on. Can be `false` only in Development |
| `CacheSeconds` | `15` | Seconds the state stays in memory, from 0 to 60. `0` queries the database on every request |

**Guarantees and limits**

- With **one API instance**, which is the supported setup, revocation applies from the next request on.
- With **several instances**, each one has its own memory. The instance that handles the change applies it immediately and the others within `CacheSeconds`.
- The check covers the tokens of the IdentityHub API. Tokens issued to other apps through [OpenID Connect](openid-connect.md#token-lifetimes) are not affected and follow their own lifetimes.
- [API keys](#api-keys) do not use this cache: the key and its owner are read from the database on every request, so revoking a key or deactivating its owner is also immediate.
- Access tokens issued before this check existed have no `tv` claim. They are refused as `token_outdated` and renewed once, without a new sign-in.

## Armazenamento de tokens no cliente

Access and refresh tokens are stored in the browser `localStorage` today. Any script that runs in the page can read both; that is why a strict Content-Security-Policy and the other client security headers in [Deployment](deployment.md#cabeçalhos-de-segurança-do-cliente) are mandatory, not optional.

Mitigations in this step: API response security headers, documented CSP for the static host, coordinated multi-tab refresh (`navigator.locks` plus `storage` events) so two tabs do not burn the same rotated refresh token, and temporary refresh failures that keep the session instead of clearing it.

Future option to evaluate: keep the access token in memory (or short-lived storage) and put the refresh token in an `HttpOnly`, `Secure`, `SameSite` cookie. Pros: XSS cannot read the refresh token. Cons: needs CSRF protection on cookie-authenticated refresh, cookie domain/`Path` design across environments, and a larger change to the auth contract. Tokens stay in `localStorage` until that work is deliberately scheduled.

## API keys

Personal API keys let scripts and integrations call the API without your email and password. A key acts on behalf of its owner, with the owner's current roles.

Create one on the **API keys** page: choose a name, a scope and an expiration (30, 90 or 365 days, or none). The full key (`ihk_...`) is shown **only once**, right after it is created. Copy it then; the server stores only its SHA-256 hash and cannot show it again.

Send the key in the `X-Api-Key` header:

```bash
curl -H "X-Api-Key: ihk_xxxxxxxx" https://localhost:5001/api/users/me
```

- **Read-only** keys accept only `GET`, `HEAD` and `OPTIONS`. Any other method returns `403` with the code `api_key_read_only`.
- **Full access** keys can also make changes, within the owner's permissions.
- Each user can have up to **10 active keys** (`409 api_key_limit_reached`). Names must be unique among active keys (`409 api_key_name_in_use`).
- Each key is limited to **60 requests per minute** (`429`).
- A revoked or expired key, or one whose owner is deactivated, gets `401` with a generic message.

| Endpoint | Purpose |
|---|---|
| `GET /api/api-keys` | Your keys, newest first, with status `Active`, `Expired` or `Revoked` |
| `POST /api/api-keys` | Creates a key and returns it once |
| `DELETE /api/api-keys/{id}` | Revokes a key (calling it again has no effect) |

Some routes require signing in with a JWT and reject API keys: managing API keys, two-factor authentication, changing your password (`POST /api/auth/change-password`), administering users and roles, and the access simulator. In Swagger, use **Authorize** with either the bearer token or the `X-Api-Key` value.
