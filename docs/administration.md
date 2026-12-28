# Administration

[← Back to the README](../README.md)

Audit log, dashboard and AI assistant.

- [Audit log](#audit-log)
  - [Critical and best-effort events](#critical-and-best-effort-events)
  - [Integrity](#integrity)
  - [Monitoring](#monitoring)
  - [Retention and limitations](#retention-and-limitations)
- [Sign-in blocks and accounts](#sign-in-blocks-and-accounts)
  - [Creating accounts with registration closed](#creating-accounts-with-registration-closed)
  - [Resetting another user's 2FA](#resetting-another-users-2fa)
  - [When an Admin loses the authenticator](#when-an-admin-loses-the-authenticator)
- [Admin dashboard](#admin-dashboard)
- [AI assistant](#ai-assistant)

## Audit log

Sensitive identity and access actions are written to the `AuditLogs` table: who did it (actor), who it was done to (target), when, from which IP and user agent, whether it succeeded, and a short detail. Failed attempts are recorded too (for example a blocked removal of the last admin).

Recorded events:

| Area | Events |
|---|---|
| Account | `Register`, `LoginSuccess`, `LoginFailed`, `LoginBlocked`, `TokenRefreshed`, `Logout`, `ProfileUpdated`, `PasswordResetRequested`, `PasswordReset`, `PasswordChanged`, `AvatarUpdated`, `AvatarRemoved`, `EmailConfirmed`, `RegistrationAttemptExistingEmail` |
| User administration | `UserCreatedByAdmin`, `UserTwoFactorReset`, `RoleAssigned`, `RoleRemoved`, `UserActivated`, `UserDeactivated`, `AdminBootstrapCreated` |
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

Create alerts for these log messages. The [operations runbook](operations.md#monitoring) has the complete list, with backups, keys and health checks:

| Message | Level | Meaning |
|---|---|---|
| `AUDIT_WRITE_FAILED event=<event> exception=<type>` | Error | An audit entry could not be written. The event is `unknown` when the entry never got its turn to be written |
| `AUDIT_INTEGRITY_BROKEN sequence=<n> reason=<reason>` | Error | The chain is broken |
| `AUDIT_CHAIN_UNSEALED_ROWS count=<n>` | Warning | On startup, the chain already exists and `n` entries have no hash. They are not sealed, and the check reports the chain as broken. See [what to do](#entries-without-a-hash) |
| `AUDIT_CHAIN_MISSING count=<n>` | Warning | On startup, the table has `n` entries and none has a hash. They are not sealed, and the check reports the chain as broken. See [what to do](#entries-without-a-hash) |
| `AUDIT_CHAIN_BACKFILLED count=<n>` | Warning | On startup, `n` entries that had no hash were sealed because `Audit:Chain:SealExistingOnStartup` is `true`. Expected only once, when [upgrading a version without the chain](#upgrading-from-a-version-without-the-chain) |
| `AUDIT_CHAIN_SEAL_ENABLED …` | Warning | On startup, outside Development, `Audit:Chain:SealExistingOnStartup` is on. Turn it off after the first start |
| `AUDIT_VERIFICATION_FAILED exception=<type>` | Error | The scheduled check could not run |
| `SESSION_VALIDATION_FAILED exception=<type>` | Error | The state of a [session](authentication.md#session-revocation) could not be read and the request got `503` |

Messages never contain the entry's details or the key. The failure count and the result of the last check are kept in memory and start again when the API restarts.

### Entries without a hash

Every entry is sealed when it is written, so once the chain exists an entry without a hash means that someone changed the database directly. The API still starts, so you can see the alert, but it never seals those entries: it logs `AUDIT_CHAIN_UNSEALED_ROWS` on every start and the check fails with `sequence_gap` or another reason above. For entries that also lost their sequence number, the status shows the position where the remaining chain ends, which can be later than the first changed entry.

Investigate who had write access to the database file and restore a [backup](operations.md#backup-and-restore) from before the change, following the [incident steps](operations.md#suspected-audit-tampering). There is no command to seal the entries again.

When **no** entry has a hash, the database either comes from a version without the chain or had every hash removed. The API cannot tell one from the other, so by default it seals nothing: it logs `AUDIT_CHAIN_MISSING` and the check fails with `sequence_gap`. New events are sealed normally, so from the next start on the message is `AUDIT_CHAIN_UNSEALED_ROWS`, and the check keeps failing.

- If you are upgrading from a version without the chain, follow the steps below.
- In any other situation, treat it as tampering: do not turn the option on, restore the backup and investigate as above.

#### Upgrading from a version without the chain

`Audit:Chain:SealExistingOnStartup` (default `false`) allows the API to seal the existing entries on startup. It acts only when the table has entries and none has a hash; otherwise it does nothing.

1. Back up the database.
2. Set `Audit:Chain:SealExistingOnStartup` to `true` **before the first start of the new version**.
3. Start the API and look for `AUDIT_CHAIN_BACKFILLED` with the number of entries you expected.
4. Run the check and confirm `verified: true`.
5. Set the option back to `false` and restart.

If the new version already ran without the option, it may have sealed new events, and then the option no longer has any effect. Stop the API, restore the backup from before the upgrade and start again from step 2; what happened after that backup is lost.

### Retention and limitations

- **Every entry is kept.** There is no endpoint to edit, delete or purge the audit log. Any future purge must be an explicit administrative procedure that records its cut-off point.
- **Personal data has no retention period.** Entries keep the email, IP address and user agent of the people involved, indefinitely.
- **Accounts cannot be deleted or exported.** An Admin can only deactivate an account, which keeps all of its data. Today, a request to erase or export someone's data means working by hand in the database. Changing or removing audit entries also makes the integrity check fail, and existing backups still hold the data. Before opening registration to the public, define and test how you will anonymize an account.
- **One API instance.** Entries are ordered by a lock inside the process. Running several instances needs a lock in the database first; until then, a unique index only prevents two entries from sharing a sequence number.
- **The same rule covers access requests.** Checking the open requests and the pending limit and creating the new one happen under a lock per requester, also inside the process. With several instances, a unique index still allows only one open request per person and role, but `MaxPendingPerUser` could be exceeded.
- **Entries from versions before the chain** are sealed only when you [ask for it](#upgrading-from-a-version-without-the-chain), and only when no entry in the table has a hash yet. Changes are detected only from that moment on.
- **Rewriting part of the chain without the key** is detected: whoever can write to the database can change or remove entries and their hashes, but the check then fails, also after a restart. There are two exceptions, described below: removing the most recent entries and having the key.
- **Removing the most recent entries** does not break the chain, because nothing after them points to what is missing. Keep database backups in another system to cover this case.
- **Removing the hash of every entry** makes the table look like one from before the chain. It is detected while `Audit:Chain:SealExistingOnStartup` is off: nothing is sealed and the check fails. With the option on, the next start seals the table again, with any change made to it, so keep it off except for the upgrade. The signs of misuse are `AUDIT_CHAIN_BACKFILLED` in the log of a database that already had a chain, and hashes that differ from those in a backup. Send the logs and the backups to another system.
- **Changing the key** without keeping the old one in `Audit:PreviousIntegrityKeys` makes the entries sealed with it fail the check ([rotation steps](operations.md#audit-integrity-key)). This includes changing `Jwt:Key` in Development when `Audit:IntegrityKey` is empty.
- **Someone with the key** and write access to the database can rebuild the chain. Keep the key out of the database and its backups.

### Endpoints

Permission `audit.read`:

- `GET /api/audit-logs`: paged list, newest first (entries with the same time follow `sequence`, highest first). Query parameters: `search` (actor or target email, up to 256 characters), `action`, `succeeded`, `from`, `to`, `page` (1–100000), `pageSize` (1–100).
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
- `TotpKeyUnreadable` means the authenticator key of that user cannot be decrypted with the current Data Protection key ring ([Authenticator keys at rest](authentication.md#authenticator-keys-at-rest)). The user can still sign in with a recovery code, or an Admin can [reset their 2FA](#resetting-another-users-2fa).

### Creating accounts with registration closed

Public registration is closed by default outside Development ([Public registration](authentication.md#public-registration)). Accounts are then created by someone with `users.manage`, in **Users** > **Create user** or with `POST /api/users`:

1. Fill in the name, the email, an optional phone, a **temporary password** (same rules as registration: at least 8 characters, an uppercase letter, a lowercase letter and a digit) and at least one role.
2. Hand the temporary password to the person through a secure channel (in person, a password manager share or a separate messaging app). Never send it in the same email as the sign-in address. The system sends no email and no invitation link, and never shows the password again.
3. At the first sign-in the person must choose a new password, exactly like the first Admin ([Pending password change](authentication.md#pending-password-change)). Until then every other call returns `403 password_change_required`.

With `Registration:RequireEmailConfirmation = true` the account is created with an **unconfirmed** email and no confirmation email is sent. The first sign-in then answers `403 email_not_confirmed`; the person uses **Resend confirmation email** on the sign-in screen (or resets the password, which also confirms the email). Accounts created with the `Admin` role are never blocked by this rule.

The audit log records `UserCreatedByAdmin` with the actor, the new account, its masked email and the role names (`roles Support,User`). An email already in use answers `409 user_already_exists`; an unknown role, `400 role_not_found`. Roles follow the [privilege rules](access-control.md#creating-accounts-and-resetting-2fa).

### Resetting another user's 2FA

For someone who lost the authenticator and the recovery codes. In **Users**, the **Reset 2FA** button appears for an account with 2FA on (never for your own: use **Profile** > **Security**). The dialog lists the effects and asks for **your own password**. With the API: `DELETE /api/users/{id}/two-factor` with `{ "password": "...", "language": "pt" }`, answering `204`.

In one transaction, with the audit entry:

- 2FA is turned off, and the authenticator key and every recovery code are deleted;
- every refresh token of the user is revoked, so every session ends;
- every active API key of the user is revoked (`ApiKeysRevoked`, reason `two_factor_reset`);
- the user's token version increases, so access tokens already issued stop working.

After the commit, the session cache of the user is cleared and their OpenID Connect tokens and authorizations are revoked. The audit log records `UserTwoFactorReset` with the actor, the target, the masked email and only counts (`recovery_codes 8; sessions 2; api_keys 1`). When email is configured (`Email:Provider = Smtp`), the user receives a short notice that an administrator reset their 2FA, with a link to the sign-in page and no name, code or key; a failed delivery never changes the result.

A wrong password answers `400 invalid_password` and changes nothing; the attempts count toward the [sign-in block](authentication.md#sign-in-blocking) of **your** account, and after 5 the dialog shows the block (`429 login_temporarily_blocked`) until it ends. Other answers: `404 user_not_found`, `409 two_factor_not_enabled`, `409 cannot_reset_own_two_factor`, `403 admin_account_restricted` or `403 privilege_escalation`.

### When an Admin loses the authenticator

Keep **at least two active Admins** with their own authenticators, so one can reset the other with the steps above. The last-resort procedure below is for the case where no Admin can sign in; it changes the database directly, outside the audit chain.

1. Stop the API and **copy the database file and the Data Protection key ring** before anything else ([What to save](operations.md#what-to-save)).
2. With the SQLite command line, find the account by its email and turn 2FA off for that account only, deleting its authenticator key and recovery codes. Type the email at the prompt; do not put it, or any secret, in shell history or scripts.

   ```sql
   SELECT Id, Email FROM AspNetUsers WHERE NormalizedEmail = upper('<email>');
   UPDATE AspNetUsers SET TwoFactorEnabled = 0, TokenVersion = TokenVersion + 1 WHERE Id = '<id>';
   DELETE FROM AspNetUserTokens WHERE UserId = '<id>' AND LoginProvider = '[AspNetUserStore]';
   ```

3. Start the API, sign in with the password, run **Verify integrity** on the **Audit** page (the chain is not touched by these statements, so it must still report intact) and turn 2FA on again in **Profile** > **Security**.
4. Record the intervention in your own change log: the database holds no audit entry for it.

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
