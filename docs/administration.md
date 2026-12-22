# Administration

[← Back to the README](../README.md)

Audit log, dashboard and AI assistant.

- [Audit log](#audit-log)
  - [Critical and best-effort events](#critical-and-best-effort-events)
  - [Integrity](#integrity)
  - [Monitoring](#monitoring)
  - [Retention and limitations](#retention-and-limitations)
- [Sign-in blocks and accounts](#sign-in-blocks-and-accounts)
- [Admin dashboard](#admin-dashboard)
- [AI assistant](#ai-assistant)

## Audit log

Sensitive identity and access actions are written to the `AuditLogs` table: who did it (actor), who it was done to (target), when, from which IP and user agent, whether it succeeded, and a short detail. Failed attempts are recorded too (for example a blocked removal of the last admin).

Recorded events:

| Area | Events |
|---|---|
| Account | `Register`, `LoginSuccess`, `LoginFailed`, `LoginBlocked`, `TokenRefreshed`, `Logout`, `ProfileUpdated`, `PasswordResetRequested`, `PasswordReset`, `PasswordChanged`, `AvatarUpdated`, `AvatarRemoved`, `EmailConfirmed`, `RegistrationAttemptExistingEmail` |
| User administration | `RoleAssigned`, `RoleRemoved`, `UserActivated`, `UserDeactivated`, `AdminBootstrapCreated` |
| Roles | `RoleCreated`, `RoleUpdated`, `RoleDeleted`, `RolePermissionsChanged` |
| Sessions | `SessionRevoked`, `OtherSessionsRevoked`, `TokenRejected` |
| Two-factor | `TwoFactorSetupStarted`, `TwoFactorEnabled`, `TwoFactorDisabled`, `TwoFactorRecoveryCodesRegenerated`, `TwoFactorLoginFailed`, `TotpKeyUnreadable` |
| API keys | `ApiKeyCreated`, `ApiKeyRevoked` |
| Temporary access | `AccessRequested`, `AccessApproved`, `AccessDenied`, `AccessCancelled`, `AccessRevoked`, `AccessExpired` |
| AI assistant | `AssistantQuery` |
| OpenID Connect | `OidcClientCreated`, `OidcClientUpdated`, `OidcClientDeleted`, `OidcClientSecretRotated`, `OidcKeysRotated`, `OidcConsentGranted`, `OidcConsentDenied`, `OidcConsentRevoked` |
| Operations | `BackupStarted`, `AllSessionsRevoked` |
| Audit log | `AuditVerified` |

- Passwords, access/refresh/reset tokens, hashes and request bodies are never stored. Details hold only short text such as a role name, the names of the changed profile fields or an error code.

### Critical and best-effort events

Every event has a fixed classification:

| Classification | Events | If the audit entry cannot be written |
|---|---|---|
| **Critical** | Password, profile and 2FA changes, account activation and deactivation, roles and their permissions, API keys, session revocation, approved, denied and revoked temporary access, OIDC clients and keys, granted and revoked consents, revocation of all sessions, creation of the first Admin | The operation is undone and the API answers `503` with the code `audit_unavailable` |
| **Best effort** | Everything else: registration, sign-in and sign-out, token refresh, rejected access tokens, password reset requests, the start of 2FA setup, denied consents, profile pictures, temporary access requests, cancellations and expirations, assistant queries, manual backups, integrity checks | The operation completes, and the failure is counted and logged |

A critical operation and its audit entry are saved in the same database transaction: either both exist or neither does. Failed attempts at a critical operation change nothing, so they are recorded as best effort.

### Integrity

Each entry has a sequence number and an HMAC-SHA256 hash that covers its content and the hash of the previous entry. Changing, removing or inserting an entry breaks the chain from that point on.

- The key is `Audit:IntegrityKey`. It is required outside Development; in Development, an empty value derives a key from `Jwt:Key`. See [how to set it](configuration.md#audit-integrity-key).
- The API checks the whole chain on startup and then every `Audit:VerifyIntervalMinutes` (default 1440; `0` turns the periodic check off). It can also be checked on demand.
- Database triggers refuse any `UPDATE` or `DELETE` on `AuditLogs`, and the application refuses them too. The triggers are written for SQLite: another database needs its own version, and a migration that rebuilds the table must create them again.

When the chain is broken, the status shows the first affected entry and the reason:

| Reason | Meaning |
|---|---|
| `hash_mismatch` | The content of the entry does not match its hash |
| `previous_hash_mismatch` | The entry is not linked to the one before it |
| `sequence_gap` | An entry is missing or outside the sequence |
| `unknown_key` | The entry was sealed with a key that is neither the active one nor in `Audit:PreviousIntegrityKeys` |

### Monitoring

Create alerts for these log messages. The [operations runbook](operacao.md#monitoramento) (in Portuguese) has the complete list, with backups, keys and health checks:

| Message | Level | Meaning |
|---|---|---|
| `AUDIT_WRITE_FAILED event=<event> exception=<type>` | Error | An audit entry could not be written. The event is `unknown` when the entry never got its turn to be written |
| `AUDIT_INTEGRITY_BROKEN sequence=<n> reason=<reason>` | Error | The chain is broken |
| `AUDIT_VERIFICATION_FAILED exception=<type>` | Error | The scheduled check could not run |
| `SESSION_VALIDATION_FAILED exception=<type>` | Error | The state of a [session](authentication.md#session-revocation) could not be read and the request got `503` |

Messages never contain the entry's details or the key. The failure count and the result of the last check are kept in memory and start again when the API restarts.

### Retention and limitations

- **Every entry is kept.** There is no endpoint to edit, delete or purge the audit log. Any future purge must be an explicit administrative procedure that records its cut-off point.
- **One API instance.** Entries are ordered by a lock inside the process. Running several instances needs a lock in the database first; until then, a unique index only prevents two entries from sharing a sequence number.
- **Entries from earlier versions** are sealed on the first start after the upgrade. Changes are detected only from that moment on. An entry without a hash inserted directly in the database is reported by the checks while the API runs, but it is sealed like an old one on the next start.
- **Removing the most recent entries** does not break the chain, because nothing after them points to what is missing. Keep database backups in another system to cover this case.
- **Changing the key** without keeping the old one in `Audit:PreviousIntegrityKeys` makes the entries sealed with it fail the check ([rotation steps](operacao.md#chave-de-integridade-da-auditoria), in Portuguese). This includes changing `Jwt:Key` in Development when `Audit:IntegrityKey` is empty.
- Someone with the key and write access to the database can rebuild the chain. Keep the key out of the database and its backups.

### Endpoints

Permission `audit.read`:

- `GET /api/audit-logs`: paged list, newest first (entries with the same time follow `sequence`, highest first). Query parameters: `search` (actor or target email, up to 256 characters), `action`, `succeeded`, `from`, `to`, `page`, `pageSize` (1–100).
  - A `search` without `from` only covers the `Audit:SearchDefaultWindowDays` days (30 by default, 1 to 365) before `to`, or before now when `to` is absent. Send `from` to search older entries. Without `search` there is no default window. The audit screen shows this under the search field.
- `GET /api/audit-logs/actions`: the available action names.
- `GET /api/audit-logs/status`: write failures since startup and the result of the last integrity check.

Permission `audit.verify`:

- `POST /api/audit-logs/verify`: checks the whole chain now. Limited to 2 requests per minute per user and recorded as `AuditVerified`.

In the client, the **Audit** page shows the integrity status above the list, with a **Verify integrity** button for those who have the permission, and the sequence number and the start of the hash of each entry.

## Sign-in blocks and accounts

- Wrong passwords block an identifier only from the connection that typed them ([Sign-in blocking](authentication.md#sign-in-blocking)). An Admin is never locked out by someone else's attempts and can sign in from another connection.
- A block ends by itself (30 minutes at most). There is no screen to lift it; in an emergency, stopping the API and deleting the rows of the `LoginThrottles` table lifts every block at once.
- **Deactivate** in user management is not affected: a deactivated account stays blocked and wrong passwords never reactivate it.
- `LoginBlocked` in the audit log marks the start of a block. It carries the user only for blocks on 2FA codes or signed-in routes, never the typed email.
- `TotpKeyUnreadable` means the authenticator key of that user cannot be decrypted with the current Data Protection key ring ([Authenticator keys at rest](authentication.md#authenticator-keys-at-rest)). The user can still sign in with a recovery code. There is no Admin action yet to reset another user's 2FA.
- With public registration closed (the default outside Development), there is no endpoint yet for an Admin to create accounts. See [Public registration](authentication.md#public-registration).

## Admin dashboard

The **Dashboard** page shows the health of the system in one place:

- Summary cards: total, active and inactive users, new users in the period (from `Register` audit events), percentage of users with 2FA, active sessions and active API keys.
- Logins per day (successful and failed, UTC days, including days with no events) and users by role (`Admin` and `User`).
- The 5 accounts with the most failed logins in the period, with masked emails (`ma***@domain.com`), and the 10 most recent audit events.

For Admins, a card also shows the state of each [health check](deployment.md#health-checks).

Each block is built from an existing module (user management, audit log, 2FA, sessions, API keys). If a module is missing, its block is left out of the response and of the page, with no placeholder values.

Endpoint (permission `dashboard.read`): `GET /api/admin/dashboard?days=7`. `days` accepts `7`, `30` or `90` (default `7`); any other value returns `400`. Responses are cached in memory for 60 seconds per period.

## AI assistant

Users with the `assistant.use` permission can ask questions in natural language on the **Assistant** page (for example "who had a failed login in the last 24 hours?" or "how many active admins are there?"). The answers come from the system's real data.

- The model never touches the database. It can only call read-only tools defined by the API: `count_users`, `search_users`, `get_user`, `list_audit_events` and `count_audit_events`. The API validates every parameter before running a tool.
- Each tool needs the same permission as the equivalent endpoint, checked against the caller's effective permissions (permanent roles plus active temporary grants). The model is only offered the tools the caller may use, and a call to any other tool returns `permission_denied` without running it; the denial is audited as `AssistantToolDenied` with the tool name and the missing permission.

  | Tool | Permission | Equivalent endpoint |
  |---|---|---|
  | `count_users` | `users.read` | `GET /api/users` |
  | `search_users` | `users.read` | `GET /api/users` (query up to 100 characters, at most 20 results) |
  | `get_user` | `users.read` | `GET /api/users` |
  | `list_audit_events` | `audit.read` | `GET /api/audit-logs` (at most 25 events) |
  | `count_audit_events` | `audit.read` | `GET /api/audit-logs` |

- Tool results never include passwords, hashes, tokens, security stamps, IDs, IP addresses or user agents, and never more fields than the equivalent endpoint. Each question is recorded in the audit log as `AssistantQuery` with only the names of the tools used.
- No conversation is stored on the server. The history lives only in the browser tab and is lost on "New conversation" or reload.
- `POST /api/assistant/chat` requires the `assistant.use` permission and is limited to 10 requests per minute per user.

The assistant is disabled by default (`Ai:Provider = Disabled`), and the endpoint answers `503` with the code `ai_disabled`. To enable it, set `Ai:Provider` to `Anthropic` and provide the API key with user-secrets:

```bash
cd IdentityHubServer
dotnet user-secrets set "Ai:Provider" "Anthropic" --project src/IdentityHub.Api
dotnet user-secrets set "Ai:ApiKey" "<api-key>" --project src/IdentityHub.Api
```

or the environment variables `Ai__Provider` and `Ai__ApiKey`. With a provider set and no key, the API does not start. `Ai:Model`, `Ai:MaxTokens`, `Ai:TimeoutSeconds` and `Ai:MaxToolRounds` can be changed in the `Ai` section.
