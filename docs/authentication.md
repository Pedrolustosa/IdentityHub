# Authentication

[← Back to the README](../README.md)

Sign-in, password reset, two-factor authentication, sessions and API keys.

- [Authentication and password reset](#authentication-and-password-reset)
  - [Password reset](#password-reset)
- [Two-factor authentication](#two-factor-authentication)
- [Sessions](#sessions)
- [API keys](#api-keys)

## Authentication and password reset

Users register with email and password and sign in to receive a short-lived JWT access token (15 minutes by default) and a refresh token. Refresh tokens rotate on every use.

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

Wrong codes count as failed attempts. After 5 in a row the account is temporarily locked (15 minutes, code `two_factor_locked_out`). A deactivated account stays blocked even with a valid code. `login/two-factor` and `two-factor/enable` share a limit of 5 requests per minute per IP.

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

Ending a session revokes its refresh tokens, but its current access token stays valid until it expires (15 minutes by default), because the API does not check the database on every request.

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

Some routes require signing in with a JWT and reject API keys: managing API keys, two-factor authentication, changing your password (`PUT /api/users/me`), administering users and roles, and the access simulator. In Swagger, use **Authorize** with either the bearer token or the `X-Api-Key` value.
