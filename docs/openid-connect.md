# OpenID Connect

[← Back to the README](../README.md)

How other apps sign in with IdentityHub.

- [Endpoints](#endpoints)
- [Scopes](#scopes)
- [Token lifetimes](#token-lifetimes)
- [Registering a client](#registering-a-client)
- [Manual test with curl](#manual-test-with-curl)
- [Provider configuration](#provider-configuration)

IdentityHub can act as an OpenID Connect provider, so other apps can offer **Sign in with IdentityHub**. It is built on [OpenIddict](https://documentation.openiddict.com/). Tokens issued here are only for client apps: the IdentityHub API itself still accepts only its own JWT and API keys.

Only the **Authorization Code flow with PKCE (`S256`)** is supported. Implicit, password, client credentials, device and hybrid flows are disabled, `code_challenge_method=plain` is rejected, and `redirect_uri` must exactly match one of the client's registered URIs.

## Endpoints

| Endpoint | Purpose |
|---|---|
| `/.well-known/openid-configuration` | Discovery document |
| `/.well-known/jwks` | Public signing keys |
| `/connect/authorize` | Authorization (code + PKCE) |
| `/connect/token` | Exchanges a code or refresh token (30 requests per minute per IP) |
| `/connect/userinfo` | Claims of the signed-in user |
| `/connect/logout` | Ends the provider session |
| `/connect/introspect`, `/connect/revoke` | Token introspection and revocation (confidential clients) |

## Scopes

| Scope | Claims |
|---|---|
| `openid` | `sub` (always included) |
| `profile` | `name` |
| `email` | `email`, `email_verified` (`true` once the user confirmed the email or reset the password through it; see [Email confirmation](authentication.md#email-confirmation)) |
| `roles` | `role` |
| `offline_access` | Issues a `refresh_token` |

## Token lifetimes

Authorization code 5 minutes, access and ID tokens 15 minutes, refresh tokens 14 days. Access tokens are signed JWTs. When a refresh token is used, the user's claims are reloaded from the database, and the refresh fails with `invalid_grant` if the user was deactivated, locked out, changed their password, or started setting up, turned on or turned off two-factor authentication. The immediate [session revocation](authentication.md#session-revocation) of the IdentityHub API does not cover these tokens: one already issued stays valid until it expires.

## Registering a client

Users with the `oidc.clients.manage` permission register apps on the **OIDC apps** page (`oidc.clients.read` only lets them view the list). No client exists by default.

- **Public** clients (SPA, mobile) have no secret. **Confidential** clients get a secret that is shown **only once**, right after creation or rotation; the server stores only its hash.
- Redirect URIs must be absolute, without wildcards or fragments, and use HTTPS (plain HTTP only for `localhost` and `127.0.0.1`).
- **Explicit** consent shows a consent screen the first time a user signs in to the app. **Implicit** consent skips it and should be used only for first-party apps.
- Deleting a client revokes all its user authorizations and issued tokens.
- Selecting an app shows the issuer, discovery URL and `client_id` to configure in the client app.

Users see the apps they have allowed under **Profile** > **Connected apps** and can revoke access there; revoking also invalidates the app's tokens.

| Endpoint | Purpose |
|---|---|
| `GET /api/oidc/clients`, `GET /api/oidc/clients/{id}` | Registered apps (`oidc.clients.read`) |
| `POST /api/oidc/clients` | Registers an app and returns its secret once, if confidential (`oidc.clients.manage`) |
| `PUT /api/oidc/clients/{id}` | Edits an app (`oidc.clients.manage`) |
| `POST /api/oidc/clients/{id}/rotate-secret` | Issues a new secret and returns it once; the old one stops working (`oidc.clients.manage`) |
| `DELETE /api/oidc/clients/{id}` | Deletes an app and revokes its authorizations and tokens (`oidc.clients.manage`) |
| `GET /api/oidc/my-authorizations` | Apps the signed-in user has allowed |
| `DELETE /api/oidc/my-authorizations/{id}` | Revokes access for one app |

The client app also uses these routes during sign-in to other apps:

| Endpoint | Purpose |
|---|---|
| `GET /api/oidc/authorize-info` | Data for the consent screen |
| `POST /api/oidc/consents`, `POST /api/oidc/consents/deny` | Allows or denies the requested access |
| `POST /api/oidc/session`, `DELETE /api/oidc/session` | Opens or ends the provider session |

## Manual test with curl

Register a public client with `client_id` `demo`, the redirect URI `http://localhost:8080/callback` and the scopes `openid profile email offline_access`. Then generate a PKCE pair (Git Bash, Linux or macOS):

```bash
CODE_VERIFIER=$(openssl rand -base64 48 | tr -d '=+/\n' | cut -c1-64)
CODE_CHALLENGE=$(printf '%s' "$CODE_VERIFIER" | openssl dgst -sha256 -binary | openssl base64 | tr '+/' '-_' | tr -d '=\n')
```

Open this URL in the browser, sign in and allow access:

```text
https://localhost:5001/connect/authorize?client_id=demo&response_type=code&scope=openid%20profile%20email%20offline_access&redirect_uri=http://localhost:8080/callback&code_challenge=$CODE_CHALLENGE&code_challenge_method=S256&state=xyz
```

The browser is redirected to `http://localhost:8080/callback?code=...&state=xyz`. Exchange the code within 5 minutes:

```bash
curl -X POST https://localhost:5001/connect/token \
  -d grant_type=authorization_code -d client_id=demo \
  -d code=THE_CODE -d redirect_uri=http://localhost:8080/callback \
  -d code_verifier=$CODE_VERIFIER
```

Then read the user's claims with the `access_token` from the response:

```bash
ACCESS_TOKEN=<access_token>
curl -H "Authorization: Bearer $ACCESS_TOKEN" https://localhost:5001/connect/userinfo
```

## Provider configuration

The `Oidc` section of `appsettings.json`:

| Key | Default | Meaning |
|---|---|---|
| `Issuer` | `https://localhost:5001` | Public URL of the API |
| `LoginUiUrl` | `http://localhost:4200` | URL of the client app, where the login and consent screens live |
| `KeysPath` | empty (the folder of `SigningKeyPath`) | Folder of the RSA keys and of `keys.json`, which lists them |
| `SigningKeyPath`, `EncryptionKeyPath` | `keys/oidc-signing.pem`, `keys/oidc-encryption.pem` | Keys from earlier versions, imported on the first start without `keys.json` |
| `RetiredKeyRetentionDays` | `35` | How long replaced keys still validate tokens. At least the longest token lifetime plus one day |
| `KeyRotationDays` | `0` | Automatic rotation when the active key reaches this age; `0` turns it off |
| `AuthorizationCodeLifetimeMinutes`, `AccessTokenLifetimeMinutes`, `IdTokenLifetimeMinutes`, `RefreshTokenLifetimeDays` | `5`, `15`, `15`, `14` | Lifetimes |
| `IdpCookieSameSite` | `Lax` | `SameSite` of the provider session cookie |
| `IdpSessionHours` | `8` | How long the provider session lasts |

- If there are no keys, the API creates RSA 3072 keys on startup and reuses them on later runs, so issued tokens stay valid across restarts. If `keys.json` or a listed file is missing, the API does not start. The `keys/` folder is ignored by Git.
- On Linux and macOS the key files are created with mode `0600`. On Windows, [restrict the folder with `icacls`](operations.md#environments-and-configuration).
- After signing in, the client app opens a provider session in the `IdentityHub.Idp` cookie (HttpOnly; user id, sign-in time, token version `tv` and session id `sid`). On every use it is validated against the account status, the current `TokenVersion` and the IdentityHub session that opened it, so [ending that session ends the cookie](authentication.md#provider-session-and-relying-party-tokens). Neither API keys nor the 2FA challenge token can open it. The cookie needs the API and the client app on the same site with `SameSite=Lax`; on different sites, use `SameSite=None`, which requires HTTPS. Cookies issued before the `tv` and `sid` claims were added are rejected once after deploy.
- A user who still has to change their password cannot sign in to other apps: `/connect/authorize` returns `access_denied` (`interaction_required` with `prompt=none`).
- The provider requires HTTPS in every environment, and the `IdentityHub.Idp` cookie is always `Secure`.
- Signing out of IdentityHub also ends the provider session. `/connect/logout` returns to the client's registered `post_logout_redirect_uri`, or to a "signed out" page.
- Tokens, codes, secrets and keys are never logged.

### Key rotation

The **OIDC apps** page lists the keys and, with the `oidc.clients.manage` permission, rotates them. New tokens are signed with the new key at once, without a restart. The previous keys stay in `/.well-known/jwks` and keep validating tokens until the retention ends; a daily task then removes them.

- `GET /api/oidc/keys` (`oidc.clients.read`): id, type, dates and status of each key. Never the key itself.
- `POST /api/oidc/keys/rotate` (`oidc.clients.manage`): creates new signing and encryption keys. Limited to 1 request per minute per user and recorded as `OidcKeysRotated`.

If a key leaks, rotating is not enough: follow [the incident steps](operations.md#leaked-oidc-keys).
