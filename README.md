# IdentityHub

User management platform with authentication, profiles and role-based access (Admin and User), available in Portuguese and English.

![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=c-sharp&logoColor=white) ![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![EF Core](https://img.shields.io/badge/EF_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![SQLite](https://img.shields.io/badge/SQLite-003B57?style=for-the-badge&logo=sqlite&logoColor=white) ![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white) ![Swagger](https://img.shields.io/badge/Swagger-85EA2D?style=for-the-badge&logo=swagger&logoColor=black) ![xUnit](https://img.shields.io/badge/xUnit-5E1F87?style=for-the-badge&logo=dotnet&logoColor=white)

![Angular](https://img.shields.io/badge/Angular_22-DD0031?style=for-the-badge&logo=angular&logoColor=white) ![TypeScript](https://img.shields.io/badge/TypeScript-007ACC?style=for-the-badge&logo=typescript&logoColor=white) ![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-38B2AC?style=for-the-badge&logo=tailwind-css&logoColor=white) ![Sass](https://img.shields.io/badge/Sass-CC6699?style=for-the-badge&logo=sass&logoColor=white)

## Default admin

Created automatically on the first run (section `SeedAdmin` in `IdentityHubServer/src/IdentityHub.Api/appsettings.json`):

- Email: `admin@identityhub.dev`
- Password: `Admin@123`

Change these values before using outside development.

## Server (`IdentityHubServer`)

```
cd IdentityHubServer
dotnet restore
dotnet build
dotnet test
dotnet run --project src/IdentityHub.Api
```

API at `http://localhost:5000` (Swagger at `/swagger`). The SQLite database (`app.db`), the `Admin` and `User` roles and the admin user are created on startup.

## Client (`IdentityHubClient`)

```
cd IdentityHubClient
npm install
npm start
```

App at `http://localhost:4200`.

## Password reset

By default (`Email:Provider = Log`) the reset link is not emailed: it is written to the API console log.

To send real emails, set `Email:Provider` to `Smtp` and fill in `Host`, `Port`, `UseSsl`, `FromAddress` and `FromName` in the `Email` section. Never put the SMTP username and password in `appsettings.json`; provide them with user-secrets:

```
cd IdentityHubServer
dotnet user-secrets set "Email:Username" "<username>" --project src/IdentityHub.Api
dotnet user-secrets set "Email:Password" "<password>" --project src/IdentityHub.Api
```

or with the environment variables `Email__Username` and `Email__Password`.

## Sessions

Each login starts a session. The refresh tokens issued for it share one session id, which stays the same across token rotation, and the access token carries it in the `sid` claim. Logging out ends the whole session.

- `GET /api/sessions`: active sessions of the signed-in user (device, IP, login time, last use), current one first.
- `DELETE /api/sessions/{sessionId}`: ends one of your sessions (404 if it is not yours or does not exist).
- `DELETE /api/sessions/others`: ends every session except the current one.

Ending a session revokes its refresh tokens, but its current access token stays valid until it expires (15 minutes by default), because the API does not check the database on every request.

## Audit log

Sensitive identity and access actions are written to the `AuditLogs` table: who did it (actor), who it was done to (target), when, from which IP and user agent, whether it succeeded, and a short detail.

Recorded events: `Register`, `LoginSuccess`, `LoginFailed`, `Logout`, `ProfileUpdated`, `RoleAssigned`, `RoleRemoved`, `UserActivated`, `UserDeactivated`, `PasswordResetRequested`, `PasswordReset`, `SessionRevoked`, `OtherSessionsRevoked`. Failed attempts are recorded too (for example a blocked removal of the last admin).

- Passwords, access/refresh/reset tokens, hashes and request bodies are never stored. Details hold only short text such as a role name, the names of the changed profile fields or an error code.
- Recording is best effort: if writing the audit entry fails, the error is logged and the original operation still completes.

Endpoints (Admin only):

- `GET /api/audit-logs`: paged list, newest first. Query parameters: `search` (actor or target email), `action`, `succeeded`, `from`, `to`, `page`, `pageSize` (1–100).
- `GET /api/audit-logs/actions`: the available action names.

In the client, admins see it on the **Audit** page.

## Admin assistant

Admins can ask questions in natural language on the **Assistant** page (for example "who had a failed login in the last 24 hours?" or "how many active admins are there?"). The answers come from the system's real data.

- The model never touches the database. It can only call read-only tools defined by the API: `count_users`, `search_users`, `get_user`, `list_audit_events` and `count_audit_events`. The API validates every parameter before running a tool.
- Tool results never include passwords, hashes, tokens, security stamps or raw user agents. Each question is recorded in the audit log as `AssistantQuery` with only the names of the tools used.
- No conversation is stored on the server. The history lives only in the browser tab and is lost on "New conversation" or reload.
- `POST /api/assistant/chat` is Admin only and limited to 10 requests per minute per user.

The assistant is disabled by default (`Ai:Provider = Disabled`), and the endpoint answers `503` with the code `ai_disabled`. To enable it, set `Ai:Provider` to `Anthropic` and provide the API key. Never put the key in `appsettings.json`; use user-secrets:

```
cd IdentityHubServer
dotnet user-secrets set "Ai:Provider" "Anthropic" --project src/IdentityHub.Api
dotnet user-secrets set "Ai:ApiKey" "<api-key>" --project src/IdentityHub.Api
```

or the environment variables `Ai__Provider` and `Ai__ApiKey`. Without a key the assistant stays disabled. `Ai:Model`, `Ai:MaxTokens`, `Ai:TimeoutSeconds` and `Ai:MaxToolRounds` can be changed in the `Ai` section.

## Two-factor authentication

Users can protect their account with a time-based code (TOTP) from an authenticator app such as Google Authenticator, Microsoft Authenticator or Authy.

To enable it, open **Profile → Security**, click "Enable 2FA", scan the QR code (or type the key manually) and confirm with a 6-digit code. Eight recovery codes are then shown **only once**. Copy or download them before closing. Each recovery code works a single time.

Login with 2FA has two steps:

1. `POST /api/auth/login` with email and password. If 2FA is on, the response is `{ "requiresTwoFactor": true, "challengeToken": "..." }` and no session is created. The challenge is valid for 5 minutes and cannot be used to call any other endpoint.
2. `POST /api/auth/login/two-factor` with the `challengeToken` and either `code` (6 digits) or `recoveryCode`. On success it returns the usual tokens.

Without 2FA, `login` returns `{ "requiresTwoFactor": false, "auth": { ... } }`.

Wrong codes count as failed attempts. After 5 in a row the account is temporarily locked (5 minutes, code `two_factor_locked_out`). A deactivated account stays blocked even with a valid code. `login/two-factor` and `two-factor/enable` share a limit of 5 requests per minute per IP.

Endpoints for the signed-in user (`/api/two-factor`):

- `GET status`: whether 2FA is on and how many recovery codes are left.
- `POST setup`: creates a new key and returns it with the `otpauth://` URI (409 `two_factor_already_enabled` if it is already on).
- `POST enable`: confirms a code and returns the recovery codes.
- `POST disable`: requires the current password and an app or recovery code.
- `POST recovery-codes`: requires an app code and returns 8 new codes; the old ones stop working.

Enabling, disabling or regenerating codes ends your other sessions. Keys, URIs and recovery codes are never written to the logs or the audit log. The audit log records `TwoFactorEnabled`, `TwoFactorDisabled`, `TwoFactorRecoveryCodesRegenerated` and `TwoFactorLoginFailed`.

The name shown in the authenticator app comes from `TwoFactor:Issuer` (default `IdentityHub`).

## API keys

Personal API keys let scripts and integrations call the API without your email and password. A key acts on behalf of its owner, with the owner's current roles.

Create one on the **API keys** page: choose a name, a scope and an expiration (30, 90 or 365 days, or none). The full key (`ihk_...`) is shown **only once**, right after it is created. Copy it then; the server stores only its SHA-256 hash and cannot show it again.

Send the key in the `X-Api-Key` header:

```
curl -H "X-Api-Key: ihk_xxxxxxxx" http://localhost:5000/api/users/me
```

- **Read-only** keys accept only `GET`, `HEAD` and `OPTIONS`. Any other method returns `403` with the code `api_key_read_only`.
- **Full access** keys can also make changes, within the owner's roles.
- Each user can have up to **10 active keys** (`409 api_key_limit_reached`). Names must be unique among active keys (`409 api_key_name_in_use`).
- Each key is limited to **60 requests per minute** (`429`).
- A revoked or expired key, or one whose owner is deactivated, gets `401` with a generic message.

Endpoints (signed-in user):

- `GET /api/api-keys`: your keys, newest first, with status `Active`, `Expired` or `Revoked`.
- `POST /api/api-keys`: creates a key and returns it once.
- `DELETE /api/api-keys/{id}`: revokes a key (calling it again has no effect).

Managing API keys, two-factor authentication, changing your password (`PUT /api/users/me`) and administering users and roles require signing in with a JWT. API keys are rejected on those routes. In Swagger, use **Authorize** with either the bearer token or the `X-Api-Key` value.

## Admin dashboard

Admins land on the **Dashboard** page after signing in. It shows the health of the system in one place:

- Summary cards: total, active and inactive users, new users in the period (from `Register` audit events), percentage of users with 2FA, active sessions and active API keys.
- Logins per day (successful and failed, UTC days, including days with no events) and users by role (`Admin` and `User`).
- The 5 accounts with the most failed logins in the period, with masked emails (`ma***@domain.com`), and the 10 most recent audit events.

Each block is built from an existing module (user management, audit log, 2FA, sessions, API keys). If a module is missing, its block is left out of the response and of the page, with no placeholder values.

Endpoint (Admin only): `GET /api/admin/dashboard?days=7`. `days` accepts `7`, `30` or `90` (default `7`); any other value returns `400`. Responses are cached in memory for 60 seconds per period.

## Roles and permissions

Access to admin areas is decided by **permissions** (`resource.action`), not by role names. A role grants a set of permissions, and a user has a permission when any of their roles grants it. API keys inherit the permissions of their owner's roles.

- The `Admin` role always has every permission, including ones added in future versions. Its permissions cannot be edited, and it cannot be renamed or deleted.
- `Admin` and `User` are system roles. `User` has no permissions by default.
- To create a custom role, open **Roles**, choose **New role**, give it a name and an optional description, then select its permissions and save. Assign it to users from **Users** > **Manage roles**.
- Custom roles cannot be deleted while they are assigned to users, and a change that would remove your own `roles.manage` is rejected.

Permission catalog:

| Permission | Grants |
|---|---|
| `users.read` | List and search users |
| `users.manage` | Activate, deactivate and change user roles |
| `roles.read` | View roles and the permission catalog |
| `roles.manage` | Create, edit and delete roles and change their permissions |
| `audit.read` | View the audit log |
| `dashboard.read` | View the admin dashboard |
| `assistant.use` | Use the AI assistant |

The catalog lives in code; the database only stores which permissions each custom role has. Permissions are not stored in the JWT: the server checks them on every request, from the roles in the token, with a 5-minute cache that is invalidated immediately when a role's permissions change or a role is renamed or deleted.

Endpoints (JWT only): `GET /api/permissions`, `GET/POST /api/roles`, `PUT /api/roles/{id}`, `PUT /api/roles/{id}/permissions` and `DELETE /api/roles/{id}`. `GET /api/users/me/permissions` returns the signed-in user's effective permissions.

## Profile picture

Users can add, change or remove their own photo on the **Profile** page. The photo appears in the top bar, on the profile page and in the users table; without one, the user's initials are shown.

- Accepted formats: PNG, JPEG and WebP. The server checks the real type from the file's bytes, ignores the name and `Content-Type` sent by the client, and rejects anything else (including SVG and GIF).
- The browser crops the image to a centered square and resizes it to 256×256 before uploading, which also removes EXIF metadata. The server accepts at most 2 MB per photo.
- Files are saved on disk with a name generated by the server, in the folder set by `Storage:AvatarsPath` (default `uploads/avatars`, relative to the API project). That folder is ignored by Git.
- Photos are served only to signed-in users, via `GET /api/users/{id}/avatar`. Only the owner can change their photo: `PUT /api/users/me/avatar` (multipart field `file`) and `DELETE /api/users/me/avatar`, limited to 10 requests per minute.
