# Authentication

[← Back to the README](../README.md)

Sign-in, password reset, two-factor authentication, sessions and API keys.

- [Authentication and password reset](#authentication-and-password-reset)
  - [Public registration](#public-registration)
  - [Sign-in blocking](#sign-in-blocking)
  - [Password reset](#password-reset)
  - [Email delivery](#email-delivery)
  - [Email confirmation](#email-confirmation)
  - [Account enumeration](#account-enumeration)
- [Two-factor authentication](#two-factor-authentication)
- [Sessions](#sessions)
  - [Session revocation](#session-revocation)
  - [Unauthenticated requests](#unauthenticated-requests)
  - [Provider session and relying-party tokens](#provider-session-and-relying-party-tokens)
- [Armazenamento de tokens no cliente](#armazenamento-de-tokens-no-cliente)
  - [Refresh cookie](#refresh-cookie)
  - [Cross-site protection](#cross-site-protection)
  - [Restore on load, tabs and sign-out](#restore-on-load-tabs-and-sign-out)
  - [Limits](#limits)
- [API keys](#api-keys)

## Authentication and password reset

Users register with email and password and sign in to receive a short-lived JWT access token (15 minutes by default) and a refresh token. Refresh tokens rotate on every use. The server stores only the SHA-256 hash of each refresh token (`TokenHash`); the plaintext value travels only in the `HttpOnly` refresh cookie, never in a request or response body, and is never persisted, logged or audited. See [Armazenamento de tokens no cliente](#armazenamento-de-tokens-no-cliente).

Re-presenting a refresh token that was already rotated is treated as possible theft:

- Within `Auth:RefreshTokenReuseGraceSeconds` (default `10`, range `0`–`60`; `0` disables the grace window), the API assumes a lost response or concurrent tab and issues a new pair from the current tip of the same session.
- Outside that window the whole session is revoked, the session cache is invalidated, an audit entry `RefreshTokenReuseDetected` is written, and the response is `401` with `code = refresh_token_reused`. Other sessions of the same user stay valid.

Trade-off: inside the grace window, anyone who still holds a just-rotated token can obtain one more renewal; outside it, reuse ends the session.

| Endpoint | Purpose |
|---|---|
| `GET /api/auth/registration-roles` | Roles that can be chosen when registering |
| `GET /api/auth/registration-options` | `{ roles, requireEmailConfirmation }`: the same roles, plus whether new accounts must confirm their email |
| `POST /api/auth/register` | Creates an account. Without `role`, the account gets `User`; a role outside the allowed list returns `403` with the code `role_not_allowed`. With [email confirmation](#email-confirmation) on, the answer is always `202` with the same message |
| `POST /api/auth/confirm-email` | Confirms the email with the data from the confirmation link (`204`) |
| `POST /api/auth/resend-confirmation` | Sends the confirmation link again; always the same `202` |
| `POST /api/auth/login` | Signs in; may ask for a 2FA code (see [Two-factor authentication](#two-factor-authentication)). Returns the access token in the body and sets the refresh cookie |
| `POST /api/auth/login/two-factor` | Second login step with an app or recovery code. Same answer as a completed login |
| `POST /api/auth/refresh-token` | No body. Reads the refresh cookie, rotates it and returns a new access token (the old refresh token stops working). Without the cookie: `401` with `refresh_token_missing` |
| `POST /api/auth/logout` | Ends the session of the refresh cookie and always clears the cookie (`204`), even without a session |
| `POST /api/auth/change-password` | Changes the password of the signed-in user (JWT only) and ends all of their sessions |
| `POST /api/auth/forgot-password` | Sends a reset link |
| `POST /api/auth/reset-password` | Sets a new password with the token from the link |

The roles allowed at registration come from `Registration:SelfAssignableRoles` (default: only `User`). `Admin` can never be in that list; it is granted only by another Admin.

The response is the same `401` with `code = invalid_credentials` for an unknown email and a wrong password, and each runs exactly one password-hash check, so neither the answer nor its time reveals which one happened. See [Account enumeration](#account-enumeration).

### Public registration

`Registration:PublicEnabled` decides whether anyone can create an account with `POST /api/auth/register`. When it is not set, it is `true` in Development and `false` in every other environment.

- When it is `false`, `register` answers `403` with `code = registration_closed` for every email, before any database query, and writes no audit entry. `GET /api/auth/registration-options` returns `"open": false`, the login screen hides **Create one** and opening `/register` goes back to sign-in with a message.
- When it is `true`, see [Email confirmation](#email-confirmation): with `RequireEmailConfirmation = true` the answer is always the same `202`; without it, an email in use gets `409`.
- With registration closed, an Admin (or anyone with `users.manage`) creates accounts with a temporary password ([Creating accounts with registration closed](administration.md#creating-accounts-with-registration-closed)). Public registration does not change: it never creates an account with a pending password change.

### Pending password change

Two kinds of account start with a pending password change: the first Admin from `SeedAdmin` ([Admin first access](configuration.md#admin-first-access)) and every account created by an Admin with `POST /api/users`. Both use the same mechanism:

- the sign-in answers `mustChangePassword: true` and the client opens **Change password**;
- every other call answers `403 password_change_required`, including the OpenID Connect provider; only changing the password, signing out and reading `GET /api/users/me` work;
- after the change every session ends and the person signs in again with the new password.

### Sign-in blocking

Failed sign-ins are counted per **login identifier and connection**, never per account. The connection is the client IP, or its /64 prefix for IPv6, the same key as the [request limits](configuration.md#request-limits). An attacker who types wrong passwords for the Admin blocks only their own connection; the Admin signs in normally from anywhere else.

- After 5 failures within 15 minutes, that identifier is blocked from that connection for 1 minute. Each new block in a row lasts longer: 5, 15 and then 30 minutes, the maximum. A successful sign-in from that connection clears its count; the escalation also resets after 1 hour without failures.
- While blocked, `login` answers `429` with `code = login_temporarily_blocked` and `Retry-After` in seconds. It does not look up the user, does not check the password and does not count the attempt. The answer is the same for an existing and an unknown email, and unknown emails are counted the same way.
- Wrong 2FA codes at sign-in, and wrong current passwords or codes on signed-in routes (`change-password`, `two-factor/enable`, `two-factor/disable`, `two-factor/recovery-codes`), count under the user plus the connection, with the same rules and the same `429`.
- Only an HMAC-SHA256 of the normalized identifier and the connection is stored, in the `LoginThrottles` table. The HMAC key is random, protected by Data Protection and kept as `login-throttle.key` in `DataProtection:KeysPath`. No email, user name, IP or password is stored, logged, audited or used as a metric tag. Old rows are removed by the periodic cleanup.
- The start of a block is audited once as `LoginBlocked` (best effort), without the identifier, and counted in `identityhub.auth.lockouts`.
- The table has a ceiling, `MaxEntries`. While recording a failure, the API also removes expired rows, at most 200 at a time and at most once a minute per instance, using the same rule as the periodic cleanup. When a new row would go over the ceiling, the oldest rows without an active block are removed first; a row with an active block is never removed. If every row holds an active block, the new failure is not counted (the per-connection request limit still applies) and `LOGIN_THROTTLE_CAPACITY_REACHED` is logged at most once per window. Existing and unknown identifiers follow the same rules.
- ASP.NET Core Identity's own failure lockout is no longer used. Deactivating an account by an Admin still blocks it, and wrong passwords never change that.

Settings in `Auth:LoginThrottle`, checked at startup (positive values; durations strictly increasing):

| Key | Default |
|---|---|
| `MaxFailures` | `5` |
| `Window` | `00:15:00` |
| `LockDurations` | `00:01:00`, `00:05:00`, `00:15:00`, `00:30:00` (the last one repeats) |
| `ResetAfter` | `01:00:00` |
| `UnknownAccountAuditLimit` | `5` (from 1 to 1000): audited failures for unknown accounts per connection and window, see below |
| `MaxEntries` | `20000` (from 1000 to 10000000): most rows in `LoginThrottles` |

#### What a failed sign-in records

- **Existing account, wrong password:** `LoginFailed` with the account id and its email, as before. Always recorded.
- **Unknown account:** `LoginFailed` without an account id and with the typed identifier **masked**. The same mask is used for unknown emails in `forgot-password` and `reset-password`:
  - a valid email keeps its first character, `***`, `@` and the domain: `alice@example.test` becomes `a***@example.test`. Valid means one `@`, a local part of up to 64 ASCII letters, digits and the symbols of an RFC 5322 dot-atom (such as `.`, `+`, `-` and `_`), and a domain of at least two labels made of ASCII letters, digits and hyphens, with a letter in the last one;
  - anything else (text without a valid domain, spaces, non-ASCII or control characters, more than 254 characters, empty) becomes just `***`, so a password typed in the email field leaves nothing behind, unless it has the format of an email: then its first character and the part after the `@` stay in the audit log (`Minha@Secreta1.com` becomes `M***@Secreta1.com`). Text without `@` is already refused by the request validation (`400`) and never reaches the audit.
- **Per-connection ceiling for unknown accounts:** only the first `UnknownAccountAuditLimit` failures for unknown accounts from the same connection in each `Window` are audited. The next one writes a single `LoginBlocked` event with `details = security.login_flood_detected`, without identifier or account, and the warning `LOGIN_UNKNOWN_ACCOUNT_AUDIT_SUPPRESSED`. After that nothing is audited for unknown accounts from that connection until the window ends; each skipped event is counted in `identityhub.auth.unknown_account_audit_suppressed`. The count lives in `LoginThrottles`, under its own HMAC key for the connection, and never blocks anyone.
- The answer to the client does not change: the same `401` body for existing and unknown accounts. Both paths make the same counter query, so the decision does not depend on whether the account exists. Past the ceiling, an unknown account skips one audit insert that an existing account still makes; the effect on the answer time is small compared with the password hashing, and the per-connection request limit applies.
- If the counter cannot be written, the sign-in still answers normally, the event is recorded (masked) and `LOGIN_AUDIT_COUNTER_FAILED` is logged with the exception type only.
- Events written before this change keep the identifier as it was typed: the audit chain is HMAC-linked and is never rewritten.

Limits:

- **Same connection.** Whoever shares the owner's IP or IPv6 /64 (the same NAT or office network, for example) blocks the owner too, from that connection only.
- **Distributed attacks.** Each new address gets its own 5 attempts per window. Many addresses are slowed only by the per-IP request limits and by password strength.

### Password reset

On the login screen, **Forgot password?** asks for the email and sends a link to the **Reset password** screen, where the user chooses a new password.

- `forgot-password` always returns the same message, whether or not the email is registered, so it cannot be used to find accounts. Attempts with an unknown email are still recorded in the audit log.
- A successful reset ends every session of the user, and marks the email as confirmed (the user proved they can read it).
- `forgot-password` and `reset-password` are limited to 5 requests per minute per IP.

In Development (`Email:Provider = Log`) the reset link is not emailed: it is written to the API console log. Outside Development the link is never logged, and the API only starts with `Email:Provider = Smtp`.

To send real emails, set `Email:Provider` to `Smtp` and fill in `Host`, `Port`, `Smtp:SecurityMode`, `FromAddress` and `FromName` in the `Email` section (see [SMTP security](deployment.md#smtp-security)). Provide the SMTP username and password with user-secrets:

```bash
cd IdentityHubServer
dotnet user-secrets set "Email:Username" "<username>" --project src/IdentityHub.Api
dotnet user-secrets set "Email:Password" "<password>" --project src/IdentityHub.Api
```

or with the environment variables `Email__Username` and `Email__Password`.

### Email delivery

Emails are never sent while the request waits. The API puts each message in an in-memory queue (1000 messages) and answers at once; a background worker delivers it.

- A failed send is tried again after 1, 5 and 30 seconds. After the last try the API logs `EMAIL_DELIVERY_FAILED` with the kind of email, the masked recipient (`a***@example.com`) and the exception type only.
- When the queue is full, the message is dropped and `EMAIL_QUEUE_FULL` is logged. The HTTP answer does not change.
- On a normal shutdown the API keeps delivering for up to 10 seconds. Messages still queued after that, and every queued message if the process is killed or crashes, are lost: the user has to ask again (forgot password or resend confirmation). See the [alerts](operacao.md#alertas).

### Email confirmation

`Registration:RequireEmailConfirmation` (default `false`) decides whether new accounts must confirm their email before they can sign in. It depends on working email delivery: turn it on only with `Email:Provider = Smtp` and a correct `App:ClientBaseUrl`.

When it is `false`, registration works as before, including `409` for an email already in use. That answer tells anyone whether an email has an account. Outside Development, public registration is closed by default ([Public registration](#public-registration)); if it is opened (`Registration:PublicEnabled = true`) with this option off, the API logs the warning `REGISTRATION_ENUMERATION_OPEN` on startup.

When it is `true`:

- `register` always answers `202` with the same message, whether the email is new or already in use.
- A new email gets an account with an unconfirmed email and a confirmation email. The link opens `{App:ClientBaseUrl}/confirm-email`, valid for 1 hour and usable once. The link data is in the URL fragment, which browsers do not send to servers, and the client app removes it from the address bar before calling the API. The link is never written to logs or the audit log, not even in Development.
- An email already in use gets no new account. Its owner receives a notice that someone tried to register with it, with a link to reset the password. The audit log records `RegistrationAttemptExistingEmail` with the masked email.
- `confirm-email` answers `204` on success and the same `400` (`invalid_confirmation_token`) for every failure: wrong user, wrong or expired token, or an email already confirmed. Success is audited as `EmailConfirmed`, with the masked email.
- `resend-confirmation` always answers the same `202`. It sends a new link only when the account exists and is still unconfirmed.
- Signing in with the right password and an unconfirmed email returns `403` with `code = email_not_confirmed`. The login screen then explains it and offers **Resend confirmation email**. A wrong password still gets the usual `401`.
- Accounts with the `Admin` role, including the first Admin from `SeedAdmin`, are never blocked by this rule.
- A successful password reset also confirms the email.
- Accounts created by an Admin with `POST /api/users` start unconfirmed too, and no confirmation email is sent; see [Creating accounts with registration closed](administration.md#creating-accounts-with-registration-closed).
- The `email_verified` claim of the [OpenID Connect provider](openid-connect.md) follows the confirmed state.

Before turning it on in an existing database, note that accounts created earlier have an unconfirmed email and will receive `email_not_confirmed` at their next sign-in. They can use **Resend confirmation email** or reset their password. To spare them, mark them as confirmed in the database before the change (`UPDATE AspNetUsers SET EmailConfirmed = 1;`).

`confirm-email` is limited to 10 requests per minute per IP and `resend-confirmation` to 3 per 10 minutes per IP (see [Request limits](configuration.md#request-limits)).

### Account enumeration

These are all the anonymous routes that receive an email or a user name, and what an attacker can learn from them:

| Route | Different answer? | Different time? | How it is handled |
|---|---|---|---|
| `POST /api/auth/login` | No: unknown email and wrong password give the same `401` `invalid_credentials`; a blocked identifier gets the same `429` whether it exists or not | No: each failure runs one password-hash check, using a decoy hash for unknown emails; a blocked identifier runs none, existing or not | Accepted residues below |
| `POST /api/auth/forgot-password` | No: always the same message | Small: only known emails create a reset token; the email is queued, never sent while the request waits | Accepted; measured below the hash cost |
| `POST /api/auth/register` (closed, the default outside Development) | No: always `403` `registration_closed` | No: answers before any database query | Handled |
| `POST /api/auth/register` (open, confirmation off) | Yes: `409` when the email is in use | Yes | Accepted only if someone opens it; `REGISTRATION_ENUMERATION_OPEN` warning |
| `POST /api/auth/register` (open, confirmation on) | No: always `202` with the same body | No: a new email hashes the password; an email in use hashes it against a decoy | Handled |
| `POST /api/auth/resend-confirmation` | No: always `202` | Small: only unconfirmed accounts create a token; the email is queued | Accepted |
| `POST /api/auth/reset-password` | No: unknown email and wrong token give the same `invalid_reset_token` | Small: only a database lookup | Accepted; requires a valid token to do anything |
| `POST /api/auth/confirm-email`, `POST /api/auth/login/two-factor` | Do not receive an email (user id plus token, or a challenge token) | — | Generic errors |

Accepted residues:

- **The block follows the connection.** Someone on the owner's IP or IPv6 /64 can block the owner from that connection; from anywhere else the owner signs in normally. Unknown and existing identifiers are blocked the same way, so the block reveals nothing.
- **A deactivated account with the right password** gets its own answer, because the caller already proved they know the password.
- **An unconfirmed email with the right password** gets `email_not_confirmed`, for the same reason.
- **The time of a successful operation** (a correct login, a new registration) differs from a failure; it requires the right password or a new email, so it reveals nothing new.
- **Request limits** count per IP or prefix (see [Request limits](configuration.md#request-limits)), so a slow, distributed attack is limited only by the time it takes.

## Two-factor authentication

Users can protect their account with a time-based code (TOTP) from an authenticator app such as Google Authenticator, Microsoft Authenticator or Authy.

To enable it, open **Profile → Security**, click "Enable 2FA", scan the QR code (or type the key manually) and confirm with a 6-digit code. Eight recovery codes are then shown **only once**. Copy or download them before closing. Each recovery code works a single time.

Login with 2FA has two steps:

1. `POST /api/auth/login` with email and password. If 2FA is on, the response is `{ "requiresTwoFactor": true, "challengeToken": "..." }` and no session is created. The challenge is valid for 5 minutes and cannot be used to call any other endpoint.
2. `POST /api/auth/login/two-factor` with the `challengeToken` and either `code` (6 digits) or `recoveryCode`. On success it returns the usual tokens.

Without 2FA, `login` returns `{ "requiresTwoFactor": false, "auth": { ... } }`.

The challenge is tied to the account as it was at step 1: it carries the user's version number (`tv`, see [Session revocation](#session-revocation)). If the password, the account status, the roles or the 2FA of the user change before step 2, the open challenge stops working and the answer is the same `401` with `code = invalid_challenge` given to an invalid or expired one. The user signs in again from step 1.

**Each app code works once.** Codes change every 30 seconds (one step), and the API accepts the current code, the previous one and the next one, to absorb a small difference between clocks. After a code is accepted, that code and any older one are refused as `invalid_two_factor_code`, in every route that asks for an app code, and the refusal counts as a failed attempt. In practice, the code used to turn 2FA on cannot be used again to sign in or to regenerate recovery codes: wait for the next one. Creating a new key, turning 2FA off or a reset by an Admin starts the count over. A device whose clock is more than 30 seconds off should be set to automatic time.

Wrong codes count as failed attempts for that user from that connection ([Sign-in blocking](#sign-in-blocking)): after 5, the second step answers `429` with `code = login_temporarily_blocked` and `Retry-After`. A deactivated account stays blocked even with a valid code. `login/two-factor`, `two-factor/enable` and `two-factor/recovery-codes` share a limit of 5 requests per minute per IP. Routes that check the current password (`change-password`, `two-factor/disable`) use the change-password limit (5 per 15 minutes per user).

Endpoints for the signed-in user (`/api/two-factor`):

| Endpoint | Purpose |
|---|---|
| `GET status` | Whether 2FA is on and how many recovery codes are left |
| `POST setup` | Creates a new key and returns it with the `otpauth://` URI (409 `two_factor_already_enabled` if it is already on) |
| `POST enable` | Confirms a code and returns the recovery codes |
| `POST disable` | Requires the current password and an app or recovery code |
| `POST recovery-codes` | Requires an app code and returns 8 new codes; the old ones stop working |

Enabling, disabling or regenerating codes ends your other sessions. Keys, URIs and recovery codes are never written to the logs or the audit log.

Someone with `users.manage` can [reset the 2FA of another user](administration.md#resetting-another-users-2fa) with `DELETE /api/users/{id}/two-factor`, confirming with their own password. It removes the key and the recovery codes and ends every session and API key of that user.

The name shown in the authenticator app comes from `TwoFactor:Issuer` (default `IdentityHub`).

### Authenticator keys at rest

The authenticator key is encrypted with Data Protection (purpose `IdentityHub.TotpKey.v1`) and stored with the prefix `enc:v1:`. Keys saved in plain text by older versions are still read, and the API encrypts them on its next start, inside one transaction, logging `TOTP_KEYS_PROTECTED count=N failed=M`. Later starts find nothing to do and log nothing. Recovery codes are kept by ASP.NET Core Identity as before.

Codes from the app can only be checked with the same Data Protection key ring. If the key ring is lost or replaced, every app code fails with the usual `invalid_two_factor_code`, and the audit log records `TotpKeyUnreadable` (best effort, no value). The user signs in with a recovery code and turns 2FA off and on again. A user without recovery codes asks an Admin to [reset their 2FA](administration.md#resetting-another-users-2fa). Back up the key ring together with the database (see [O que salvar](operacao.md#o-que-salvar)).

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
| An Admin resetting the user's 2FA | Every API session ends; the IdP cookie is rejected; OpenIddict tokens and authorizations for that user are revoked |
| Emergency revoke-all sessions | Every API session ends (optional keep current); IdP cookies rejected via `tv`; OpenIddict tokens revoked for all users |
| Assigning or removing a role | The user's API sessions renew their tokens, with the new roles; the IdP cookie is rejected via `tv`; app OIDC tokens are **not** revoked |
| Renaming or deleting a role, or changing its permissions | The same, for every member of the role |
| Temporary access approved, revoked or expired | The same, for the user who requested it |

Role changes do not revoke refresh tokens: the session stays open and its next renewal carries the new roles.

**API keys** follow the credential events, not the session events. In the same transaction as the event, every active key of the affected user is revoked; the audit log records one `ApiKeysRevoked` event with the reason and the number of keys (never the key, its prefix or its hash), and only when at least one key was revoked. The metric `identityhub.security.api_keys_revoked` counts them by `reason`.

| Event | API keys revoked? | `reason` |
|---|---|---|
| Changing the password | Yes, the user's | `password_changed` |
| Resetting the password | Yes, the user's | `password_reset` |
| Deactivating the user | Yes, the user's; reactivating does not bring them back | `user_deactivated` |
| An Admin resetting the user's 2FA | Yes, the user's | `two_factor_reset` |
| Emergency revoke-all sessions | Yes, **every user's**, with one aggregated event | `all_sessions_revoked` |
| Ending all other sessions (`DELETE /api/sessions/others`) | No: it ends browser sessions, not integrations | — |
| Enabling or disabling your own 2FA, or regenerating recovery codes | No: the password did not change | — |

There is no endpoint for an Admin to end the sessions of one user; deactivating the user is the per-user option. The emergency revoke-all is global: after it, every integration needs a new key, so use it only during an incident.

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
- Access tokens and 2FA challenges are accepted only when signed with `HS256` and when the `kid` header names the active key (`Jwt:KeyId`) or one of `Jwt:PreviousKeys`. Any other algorithm, an unknown `kid` or no `kid` at all gets the generic `401` below, even with the right key.

### Unauthenticated requests

A request without a token, with a malformed token, with a bad signature, with an expired token or with an unknown API key gets the same `401` body, so the answer does not say which check failed:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "code": "authentication_required",
  "correlationId": "…",
  "traceId": "…"
}
```

`WWW-Authenticate` follows the scheme that was used: `Bearer` without a token, and `Bearer error="invalid_token"` (with `error_description` for a bad signature or an expired token) for a rejected JWT. A request with the `X-Api-Key` header that is refused gets `WWW-Authenticate: ApiKey`, except on the routes that accept only a JWT, which always answer `Bearer`. The `401` answers with their own code (`token_outdated`, `session_revoked`, `invalid_credentials`, `refresh_token_missing`, `refresh_token_reused`) keep it. A signed-in request without the permission gets `403` with `permission_denied`; a read-only API key on a write route gets `403` with `api_key_read_only`. Every code is listed in [API errors](erros.md) (in Portuguese).

### Provider session and relying-party tokens

The `IdentityHub.Idp` cookie stores the user id, the sign-in time, the token version (`tv`) and the id of the IdentityHub session that opened it (`sid`). On every use, one database query, without a cache, checks that the account is active, that `tv` is the current version and that the session is still active. If any of them fails, the cookie is removed and the app gets the same answer as a browser without the cookie: the IdentityHub sign-in page, or `login_required` with `prompt=none`.

The cookie therefore stops working when its session ends: ended in **Sessions** (one session or all the others), signed out, expired, or revoked by the reuse of a refresh token. A password change, a deactivation, a 2FA reset and the global revocation also end it. Ending one session does not affect the cookies of the others.

Ending a session stops the cookie from issuing new codes, but does not revoke the tokens that apps already hold. Relying-party access tokens are JWTs valid until expiry (`Oidc:AccessTokenLifetimeMinutes`, default 15) unless the app uses introspection. Client logout also calls `DELETE /api/oidc/session` to clear the IdP cookie.

Cookies issued before the `sid` claim was added are refused. On the first start after this change, anyone with an open provider session signs in to the apps again.

## Armazenamento de tokens no cliente

The web client keeps the two tokens apart:

| Token | Where it lives | Who can read it |
|---|---|---|
| Access token (JWT, 15 minutes by default) | A variable in the tab's memory (`TokenStorageService`) | The scripts of that tab while it is open. It is never written to `localStorage`, `sessionStorage`, IndexedDB, a readable cookie, `window.name` or the URL |
| Refresh token | The `HttpOnly` refresh cookie, set by the API | Nobody in the page. The browser sends it only to `/api/auth` on the API |

`localStorage` holds only `identityhub.session` = `"1"`, which tells a new tab or a reload that a restore is worth trying, plus the language and theme. It contains no secret. The keys of the old model (`identityhub.accessToken`, `identityhub.refreshToken`, `identityhub.user`) are deleted when the app starts.

### Refresh cookie

| Attribute | Value |
|---|---|
| Name | `__Secure-IdentityHub.Refresh`; `IdentityHub.Refresh` only when the cookie is not `Secure` (Development over plain HTTP) |
| `HttpOnly` | Always |
| `Secure` | Always, except in Development with `Auth:RefreshCookie:Secure = SameAsRequest` |
| `SameSite` | `Strict` by default. `None` only by the opt-in described in [Deployment](deployment.md#refresh-cookie) |
| `Domain` | Not set: the cookie belongs to the API host only |
| `Path` | The API `PathBase` plus `/api/auth` |
| Expiry | The refresh token's own expiry |

Login and 2FA login set it, refresh rotates it, logout clears it, and a successful change or reset of the password clears it. Every response that carries a token or sets or clears the cookie has `Cache-Control: no-store`. A refresh answered `401` clears the cookie; `429` and `5xx` keep it.

The settings live in `Auth:RefreshCookie`; see [Deployment](deployment.md#refresh-cookie).

### Cross-site protection

Because the browser sends the cookie on its own, `refresh-token` and `logout` check every request before reading it:

| Rule | Rejected when |
|---|---|
| `client_header` | `X-IdentityHub-Client: web` is missing or has another value. A cross-site form cannot add the header, and a cross-site `fetch` with it needs a CORS preflight that only the allowed origins pass |
| `sec_fetch_site` | `Sec-Fetch-Site` is `cross-site` |
| `origin` | `Origin` is present and is neither in `Cors:Origins` nor the API's own origin |

A rejected request gets `403` with `code = csrf_rejected`. The cookie is not read, nothing changes and nothing is audited; the log `REFRESH_CSRF_REJECTED` names only the rule. `SameSite=Strict` is a second, independent barrier.

### Restore on load, tabs and sign-out

After `config.json` loads, a tab with the session flag calls `refresh-token` once, without holding up the start of the app. Routes wait for the answer and keep the `returnUrl`; the OpenID Connect sign-in page waits too.

| Answer | State | What the user sees |
|---|---|---|
| `200` | Signed in | The requested page |
| `400`, `401`, `403` | Signed out | The sign-in page, with no error message |
| Network error, `429`, `5xx` | Unavailable | A screen that says the session was kept, with a **Try again** button. The cookie stays |

Tabs share the cookie, so they share the session:

- Renewals run under the Web Lock `identityhub-token-refresh`, one at a time. A tab that waited reuses the token the other one just got instead of spending the cookie again. Without Web Locks, renewals in one tab run in series.
- The `identityhub-session` `BroadcastChannel` carries `token-refreshed` (the new access token and its expiry) and `logout`. Nothing else is shared between tabs.
- Only `400`, `401` and `403` from a renewal end the session. A network error, `429` or `5xx` keeps it. A renewal refused with `refresh_token_reused` during use sends the user to the sign-in page with the `errors.sessionCompromised` message.
- Sign-out clears the tab's state at once and tells the other tabs, even when the API cannot be reached.

There is one cookie for the whole browser, so two tabs can no longer hold different copies of the same refresh token. A `refresh_token_reused` therefore means that a copy was used outside this browser, which makes [reuse detection](#authentication-and-password-reset) a reliable theft signal.

### Limits

- **Script running in the page** (XSS, a compromised dependency) can still act as the user while the tab is open: it can read the access token in memory and call `refresh-token`, because the browser attaches the cookie for it. What it cannot do is copy the refresh token and keep using it elsewhere after the tab closes. The [client security headers](deployment.md#cabeçalhos-de-segurança-do-cliente), with a strict CSP, are still mandatory.
- **Sign-out without the API.** If the logout request does not arrive, the tab and the other tabs are signed out, but the cookie stays in the browser and the session stays active on the server until it expires or is ended on the **Sessions** page. The next sign-in replaces the cookie.
- **Different origins.** With `apiUrl` pointing at another origin, only `login`, `login/two-factor`, `refresh-token` and `logout` are sent with credentials. A password change or reset still revokes every session on the server, but the browser ignores the cookie removal in that answer; the stale cookie is refused (`401`) and cleared on the next renewal.
- **Clearing site data** of the API host signs the user out, like any cookie-based session.
- The [OpenID Connect provider](#provider-session-and-relying-party-tokens) and [API keys](#api-keys) are not affected by this model.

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
- Keys are also revoked automatically when the owner's password changes or is reset, when the owner is deactivated and on the emergency revoke-all (see [Session revocation](#session-revocation)).

| Endpoint | Purpose |
|---|---|
| `GET /api/api-keys` | Your keys, newest first, with status `Active`, `Expired` or `Revoked` |
| `POST /api/api-keys` | Creates a key and returns it once |
| `DELETE /api/api-keys/{id}` | Revokes a key (calling it again has no effect) |

Some routes require signing in with a JWT and reject API keys: managing API keys, two-factor authentication, changing your password (`POST /api/auth/change-password`), administering users and roles, and the access simulator. In Swagger, use **Authorize** with either the bearer token or the `X-Api-Key` value.
