# Administration

[← Back to the README](../README.md)

Audit log, dashboard and AI assistant.

- [Audit log](#audit-log)
- [Admin dashboard](#admin-dashboard)
- [AI assistant](#ai-assistant)

## Audit log

Sensitive identity and access actions are written to the `AuditLogs` table: who did it (actor), who it was done to (target), when, from which IP and user agent, whether it succeeded, and a short detail. Failed attempts are recorded too (for example a blocked removal of the last admin).

Recorded events:

| Area | Events |
|---|---|
| Account | `Register`, `LoginSuccess`, `LoginFailed`, `Logout`, `ProfileUpdated`, `PasswordResetRequested`, `PasswordReset`, `PasswordChanged`, `AvatarUpdated`, `AvatarRemoved` |
| User administration | `RoleAssigned`, `RoleRemoved`, `UserActivated`, `UserDeactivated`, `AdminBootstrapCreated` |
| Roles | `RoleCreated`, `RoleUpdated`, `RoleDeleted`, `RolePermissionsChanged` |
| Sessions | `SessionRevoked`, `OtherSessionsRevoked` |
| Two-factor | `TwoFactorEnabled`, `TwoFactorDisabled`, `TwoFactorRecoveryCodesRegenerated`, `TwoFactorLoginFailed` |
| API keys | `ApiKeyCreated`, `ApiKeyRevoked` |
| Temporary access | `AccessRequested`, `AccessApproved`, `AccessDenied`, `AccessCancelled`, `AccessRevoked`, `AccessExpired` |
| AI assistant | `AssistantQuery` |
| OpenID Connect | `OidcClientCreated`, `OidcClientUpdated`, `OidcClientDeleted`, `OidcClientSecretRotated`, `OidcConsentGranted`, `OidcConsentRevoked` |

- Passwords, access/refresh/reset tokens, hashes and request bodies are never stored. Details hold only short text such as a role name, the names of the changed profile fields or an error code.
- Recording is best effort: if writing the audit entry fails, the error is logged and the original operation still completes.

Endpoints (permission `audit.read`):

- `GET /api/audit-logs`: paged list, newest first. Query parameters: `search` (actor or target email), `action`, `succeeded`, `from`, `to`, `page`, `pageSize` (1–100).
- `GET /api/audit-logs/actions`: the available action names.

In the client, the log is on the **Audit** page.

## Admin dashboard

The **Dashboard** page shows the health of the system in one place:

- Summary cards: total, active and inactive users, new users in the period (from `Register` audit events), percentage of users with 2FA, active sessions and active API keys.
- Logins per day (successful and failed, UTC days, including days with no events) and users by role (`Admin` and `User`).
- The 5 accounts with the most failed logins in the period, with masked emails (`ma***@domain.com`), and the 10 most recent audit events.

Each block is built from an existing module (user management, audit log, 2FA, sessions, API keys). If a module is missing, its block is left out of the response and of the page, with no placeholder values.

Endpoint (permission `dashboard.read`): `GET /api/admin/dashboard?days=7`. `days` accepts `7`, `30` or `90` (default `7`); any other value returns `400`. Responses are cached in memory for 60 seconds per period.

## AI assistant

Admins can ask questions in natural language on the **Assistant** page (for example "who had a failed login in the last 24 hours?" or "how many active admins are there?"). The answers come from the system's real data.

- The model never touches the database. It can only call read-only tools defined by the API: `count_users`, `search_users`, `get_user`, `list_audit_events` and `count_audit_events`. The API validates every parameter before running a tool.
- Tool results never include passwords, hashes, tokens, security stamps or raw user agents. Each question is recorded in the audit log as `AssistantQuery` with only the names of the tools used.
- No conversation is stored on the server. The history lives only in the browser tab and is lost on "New conversation" or reload.
- `POST /api/assistant/chat` requires the `assistant.use` permission and is limited to 10 requests per minute per user.

The assistant is disabled by default (`Ai:Provider = Disabled`), and the endpoint answers `503` with the code `ai_disabled`. To enable it, set `Ai:Provider` to `Anthropic` and provide the API key with user-secrets:

```bash
cd IdentityHubServer
dotnet user-secrets set "Ai:Provider" "Anthropic" --project src/IdentityHub.Api
dotnet user-secrets set "Ai:ApiKey" "<api-key>" --project src/IdentityHub.Api
```

or the environment variables `Ai__Provider` and `Ai__ApiKey`. With a provider set and no key, the API does not start. `Ai:Model`, `Ai:MaxTokens`, `Ai:TimeoutSeconds` and `Ai:MaxToolRounds` can be changed in the `Ai` section.
