# Operations

[← Back to the README](../README.md)

Runbook for whoever keeps IdentityHub running in production: deploy, key rotation, incidents, monitoring and backup.

- [Environments and configuration](#environments-and-configuration)
- [Deploy](#deploy)
- [Rollback](#rollback)
- [Planned rotation](#planned-rotation)
- [Refresh cookie troubleshooting](#refresh-cookie-troubleshooting)
- [Incidents](#incidents)
- [Monitoring](#monitoring)
- [Observability](#observability)
- [Backup and restore](#backup-and-restore)
- [Token retention](#token-retention)
- [Known limitations](#known-limitations)

In the commands, `<api>` is the API address and `<token>` is an Admin's access token. Never paste keys, passwords or tokens into tickets, chats or this repository.

## Environments and configuration

The API does not start if a rule is broken: it lists every problem by the name of the setting, never by its value. The full reference is in [Configuration](configuration.md).

| Environment variable | Development | Production |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Development` | `Production` |
| `ConnectionStrings__Default` | Optional (`app.db` in the API folder) | Path on a persistent disk |
| `Jwt__Key`, `Jwt__KeyId` | Key required; `KeyId` optional (`k1`) | Key required, from a secrets vault |
| `Audit__IntegrityKey`, `Audit__IntegrityKeyId` | Optional: when empty, it is derived from `Jwt:Key` | Required and different from `Jwt:Key` |
| `Oidc__Issuer`, `Oidc__LoginUiUrl` | Optional | Required, with the public URLs in `https` and not on a local host |
| `Oidc__KeysPath` | Optional (`keys/` in the API folder) | Persistent folder, outside the published folder |
| `DataProtection__KeysPath` | Optional (`keys/dataprotection`) | Persistent folder for the ASP.NET Data Protection keys |
| `DataProtection__ProtectionMode` | `None` only in Development | `Certificate` (recommended) or `Dpapi` (Windows only) |
| `DataProtection__CertificatePath` / `CertificatePassword` | With `Certificate` | PFX and password; the password only through an external secret |
| `Email__Provider`, `Email__Host`, `Email__Port`, `Email__FromAddress` | Optional (`Log`) | Required (`Smtp`) |
| `Email__Smtp__SecurityMode` | Optional (`StartTls`); `None` accepted | `StartTls` or `SslOnConnect`; `None` is refused |
| `Email__Username`, `Email__Password` | Not used with `Log` | When the SMTP server requires them |
| `AllowedHosts`, `Cors__Origins__0` | Optional | Required. `AllowedHosts` without `*`, empty entries or local hosts (`*.domain` is accepted) |
| `RateLimiting__Enabled` | Optional | Must be `true` |
| `RateLimiting__Ipv6PrefixLength` | Optional (`64`) | Optional (`64`, from `48` to `128`) |
| `Registration__RequireEmailConfirmation` | Optional (`false`) | Optional (`false`); see [Email confirmation](authentication.md#email-confirmation) |
| `ForwardedHeaders__KnownProxies__0` | Optional | Required behind a proxy |
| `App__ClientBaseUrl` | Optional | Public URL of the client, in `https` and not on a local host |
| `Backup__Enabled`, `Backup__Path` | Optional | Recommended; `Path` on another disk |
| `SeedAdmin__Email`, `SeedAdmin__Password` | Only while there is no Admin | Only while there is no Admin; remove them afterwards |
| `Ai__Provider`, `Ai__ApiKey` | Optional | Optional |

To generate a key, use the command in [Generating the JWT key](configuration.md#generating-the-jwt-key). Each key and each environment has its own value.

The OIDC key folder must be readable and writable only by the account that runs the API. On Linux and macOS, the API already writes each file with `0600` permissions. On Windows, apply the equivalent ACL once:

```powershell
icacls "<key folder>" /inheritance:r /grant:r "<API account>:(OI)(CI)M"
```

## Deploy

The full procedure, including package verification, is in [Releases and deployment](deployment.md#releases-and-deployment).

1. Download the version's packages from **Releases** (`IdentityHub-Api-X.Y.Z.zip`, `IdentityHub-Client-X.Y.Z.zip` and `SHA256SUMS`), check the hashes and the attestation ([how](deployment.md#verifying-what-you-downloaded)) and read the **Contract and data changes** block of the notes. The artifacts CI generates on each push to `master` are kept for only 7 days: use them for tests, not for production.
2. Create a backup and write down the file name it returns:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/admin/backups
   ```

3. Stop the API. Only one instance may use the database.
4. Replace the published folder with the new artifact. The database, the OIDC keys, the Data Protection keys, the avatars and the backups must be outside it. `IdentityHub.Idp` cookies issued before the `tv` and `sid` claims stop working: each user signs in again once.
5. Start the API. Pending migrations are applied at startup, by `DatabaseInitializer`.
6. Check in the `APP_STARTED` log that the version and build are the expected ones and wait for `GET <api>/health/ready` to answer `200`. If the status is `Degraded`, see the details at `GET <api>/api/admin/health`.
7. Publish the client (the release's `IdentityHub-Client-X.Y.Z.zip`) and change only the environment's `config.json`:
   - `{ "apiUrl": "" }` behind a reverse proxy on the same origin (see [Deployment](deployment.md#client-runtime-configuration));
   - or `{ "apiUrl": "https://<environment-api>" }` with CORS in the API pointing to the client's exact origin.
   Make sure `config.json` (and `index.html`) are served with `Cache-Control: no-store`. No rebuild is needed to promote the artifact between environments.
8. Sign in.

> [!IMPORTANT]
> The `HashRefreshTokens` migration revokes every refresh token and increments every user's `TokenVersion`. **Every session ends** and access tokens already in circulation are rejected; everyone has to sign in again. Database backups taken **before** that migration still contain refresh tokens in plaintext (already revoked in the new database). Protect or discard those backups according to your retention policy.

> [!IMPORTANT]
> The `RevokeRefreshTokensForCookieDelivery` migration comes with the delivery of the refresh token in an `HttpOnly` cookie. It revokes every active refresh token and increments every user's `TokenVersion`, in a single transaction and without changing the schema: **this deploy signs everyone out**. Its `Down()` is empty on purpose, because the revoked tokens must not become valid again; the rollback is done by [restoring the backup](#restore) from step 2. Publish the new API and the new client together: the old client does not know how to use the cookie.

## Rollback

1. Stop the API.
2. If the deploy applied any migration, [restore the backup](#restore) taken before it. Migrations are not undone automatically, and the previous version does not know the new database. Whatever was written after the backup is lost.
3. If there was no migration, keep the database.
4. Publish the packages of the previous version, API and client. They are still in **Releases**.
5. Start the API and check the version in `APP_STARTED` and `/health/ready`.

To find out whether there was a migration, see the **Contract and data changes** block of the release notes, which lists the migrations added since the previous version.

### Reverting a migration

The recommendation is still to **restore the backup** taken before the deploy. Reverting with `dotnet ef database update <previous migration>` is only for investigation on a copy of the database, and this is what each `Down()` does:

| Migration | What reverting does |
|---|---|
| `HashRefreshTokens` | Brings back the `Token` and `ReplacedByToken` columns and the unique index on `Token`. A hash cannot be turned back into the token, so each row gets a random value that does not work as a token, loses its successor and is **revoked** if it was still active: every session ends and everyone signs in again. Works with an empty database or with data |
| `RevokeRefreshTokensForCookieDelivery` | Nothing. The revoked tokens do not become valid again |
| `AddLoginThrottles` | Removes the `LoginThrottles` table and its indexes; blocks in progress disappear |
| `RemoveOrphanedUserRecords` | Nothing. The deleted records do not come back |
| `AddUserForeignKeys` | Removes the foreign keys and the `IX_AccessRequests_DeciderId` index; the tables are recreated with the same data |
| `AddPaginationIndexes` | Removes the `IX_AspNetUsers_FullName`, `IX_AccessRequests_CreatedAt` and `IX_AccessRequests_Status_CreatedAt` indexes; no data changes |
| `AddTwoFactorLastStep` | Removes the `TwoFactorLastStep` column from `AspNetUsers`; only the record of the last accepted 2FA code is lost, and no key or recovery code changes |
| `AddOpenAccessRequestUniqueIndex` | Removes the `IX_AccessRequests_RequesterId_RoleId` index; the duplicate requests the migration closed stay closed |
| `AddUserSearchName` | Removes the `SearchName` column and its index from `AspNetUsers` and brings back the `IX_AspNetUsers_FullName` index; no other data changes. Migrating forward again refills the column at startup |

### Foreign keys to users

The `RemoveOrphanedUserRecords` and `AddUserForeignKeys` migrations link `RefreshTokens`, `ApiKeys` and `AccessRequests` to the `AspNetUsers` table.

> [!WARNING]
> **The first one deletes data.** It removes the refresh tokens, API keys and access requests whose user no longer exists, and clears the `DeciderId` of requests whose approver no longer exists (the masked `DeciderEmail` stays). Take the [backup](#backup-and-restore) before the deploy.

Before applying them, count the orphans on a copy of the database:

```sql
SELECT 'RefreshTokens', COUNT(*) FROM RefreshTokens WHERE UserId NOT IN (SELECT Id FROM AspNetUsers)
UNION ALL SELECT 'ApiKeys', COUNT(*) FROM ApiKeys WHERE UserId NOT IN (SELECT Id FROM AspNetUsers)
UNION ALL SELECT 'AccessRequests', COUNT(*) FROM AccessRequests WHERE RequesterId NOT IN (SELECT Id FROM AspNetUsers)
UNION ALL SELECT 'AccessRequests (approver)', COUNT(*) FROM AccessRequests
  WHERE DeciderId IS NOT NULL AND DeciderId NOT IN (SELECT Id FROM AspNetUsers);
```

If there are orphaned requests you need to keep, export them first. The second migration recreates the three tables with `PRAGMA foreign_keys`, which SQLite does not accept inside a transaction, and EF warns about this when applying it: if the process dies halfway, restore the backup instead of trying again. After the second migration, deleting a user removes their refresh tokens and API keys, and is refused while there are access requests they made or decided. The application does not delete users: it only deactivates them.

## Planned rotation

### JWT key

Nobody is signed out: the old tokens stay valid until they expire.

1. Generate a new key.
2. Move the current key to the list of previous keys and configure the new one with a different `KeyId`:

   ```text
   Jwt__KeyId=k2
   Jwt__Key=<new key>
   Jwt__PreviousKeys__0__KeyId=k1
   Jwt__PreviousKeys__0__Key=<previous key>
   ```

3. Restart the API. New tokens already carry the new `kid`.
4. After `Jwt:AccessTokenMinutes` plus 5 minutes (20 minutes with the default value), remove the `Jwt__PreviousKeys__*` items and restart.

The API only accepts `HS256` tokens whose `kid` is that of the active key or of one of the previous ones. A token without a `kid`, or with a `kid` that has left the configuration, gets `401`.

Do not reuse a `KeyId`. In Development, with an empty `Audit:IntegrityKey`, changing `Jwt:Key` also changes the derived audit key, and verification of the old entries starts to fail. Configure an `Audit:IntegrityKey` of its own before the change.

### Audit integrity key

1. Verify the chain before the change, so that an old problem is not mistaken for the rotation:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/audit-logs/verify
   ```

2. Configure the new key and keep the previous one:

   ```text
   Audit__IntegrityKeyId=k2
   Audit__IntegrityKey=<new key>
   Audit__PreviousIntegrityKeys__0__KeyId=k1
   Audit__PreviousIntegrityKeys__0__Key=<previous key>
   ```

3. Restart the API and verify the chain again.

The previous keys stay in the list **for as long as there are entries sealed with them**. Without the key, verification stops at the first entry with the reason `unknown_key`.

### OIDC keys

1. In the client, open **OIDC apps** and use **Rotate keys**, or call the API:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/oidc/keys/rotate
   ```

2. Check that `<api>/.well-known/jwks` has the new key and the previous one.

No restart is needed. The previous keys are retained for `Oidc:RetiredKeyRetentionDays` (35 days): they stay published and keep validating the tokens already issued. A daily task removes the expired ones. With `Oidc:KeyRotationDays` greater than zero, the same task also does the rotation, recorded in the audit log with the actor `system`.

Make a copy of the key folder after each rotation.

### SMTP and AI

1. Create the new credential at the provider, without deleting the old one.
2. Change `Email__Password` (and `Email__Username`, if it changed) or `Ai__ApiKey` and restart the API.
3. Test it with a password reset or a question to the assistant.
4. Delete the old credential at the provider.

## Refresh cookie troubleshooting

The refresh token reaches the browser only in the `HttpOnly` cookie (`__Secure-IdentityHub.Refresh`, or `IdentityHub.Refresh` in Development without HTTPS). Never copy the cookie's value into tickets, logs or screenshots: it is worth as much as the session.

| Symptom | Likely cause | What to check |
|---|---|---|
| Sign-in works, but reloading the page goes back to sign-in | The browser did not store or did not send the cookie | In the browser tools, in the sign-in response: `Set-Cookie` present and with no blocking warning. Client and API on the same site with `SameSite=Strict`, or the `SameSite=None` opt-in ([topologies](deployment.md#refresh-cookie)). `https` on both sides outside Development. The `Path` must cover `/api/auth` after the proxy |
| `refresh-token` answers `401` with `refresh_token_missing` | The request arrived without a cookie | A proxy that removes `Cookie`, a `PathBase` different from the one used when the cookie was created, or site data that was cleared. It is neither measured nor audited |
| `refresh-token` or `logout` answers `403` with `csrf_rejected` | One of the [cross-site checks](authentication.md#cross-site-protection) failed | The `REFRESH_CSRF_REJECTED` log has the rule. `origin`: the client's origin is missing from `Cors:Origins`. `client_header`: a proxy removed `X-IdentityHub-Client` or the request did not come from the web client |
| API calls fail in the browser with a CORS error | Credentials without an explicit origin | `Cors:Origins` with the client's exact origin and the proxy passing on `Access-Control-Allow-Credentials` |
| The "Your session could not be restored" screen | The refresh during loading got a network error, `429` or `5xx` | `/health/ready`, `HTTP_REQUEST` with status `429`/`5xx` on `refresh-token`. The cookie was kept; the **Try again** button repeats the refresh |

The `csrf_rejected` value of the `result` tag of `identityhub.auth.refresh` goes with the `REFRESH_CSRF_REJECTED` log.

## Incidents

In any incident, write down the times in UTC and keep the logs and a copy of the database **before** changing anything.

### Leaked JWT key

Whoever has the key can create tokens for any user.

1. Generate a new key and configure `Jwt__Key` and `Jwt__KeyId` **without** putting the leaked key in `PreviousKeys`. If it is already in the list, remove it.
2. Restart the API. Every access token issued so far stops working.
3. Sign in again and do the [full revocation](#full-revocation).
4. Investigate the audit log from the likely date of the leak: roles assigned, users reactivated, API keys and OIDC apps created.
5. Revoke whatever is not recognized and change the other secrets kept in the same place.

### Leaked integrity key

The key does not give access to the system but, together with write access to the database, it allows the chain to be rebuilt.

1. Verify the chain and keep a copy of the database off the server.
2. Write down the sequence and the hash of the most recent entry, on the **Audit log** screen.
3. [Rotate the key](#audit-integrity-key), keeping the leaked one in `PreviousIntegrityKeys`: it is still needed to verify the old entries.
4. From then on, the entries up to the sequence you wrote down can be trusted only when compared with the copy you kept.
5. Compare the entries of the suspect period with a backup from before the leak.

### Leaked OIDC keys

Whoever has the signing key can impersonate any user in the connected apps. Rotating is not enough, because the old key stays published during the retention period.

1. Rotate the keys. This step gives the API a new pair.
2. Cut the retention of the leaked keys to zero. The value of `Oidc:RetiredKeyRetentionDays` cannot be shorter than the life of the longest token, so the removal is manual: stop the API, delete from `keys.json` the items with `"status": "Retained"`, delete the `.pem` files they name and start the API.
3. Check that `<api>/.well-known/jwks` publishes only the new key.
4. Warn the people responsible for the apps: the old tokens stop working, the users sign in again and each app's JWKS cache must be refreshed.
5. Fix the permissions of the key folder and find out how it was read.

### Suspected audit tampering

1. Do not restart the API or change the database. Copy the database file, the `-wal` and `-shm` files next to it and the logs.
2. Run the verification and write down the sequence and the reason ([what the reasons mean](administration.md#integrity)).
3. If the reason is `unknown_key`, first check whether a key is missing from `Audit:PreviousIntegrityKeys`. If the log has `AUDIT_CHAIN_MISSING` and you are **not** upgrading from a version before the chain, someone deleted the hashes of every entry. Do not turn on `Audit:Chain:SealExistingOnStartup`: that would seal the altered content.
4. Compare the entries near the sequence with the most recent backup in which verification passes.
5. Treat the server as compromised if someone wrote directly to the database: change every key and do the [full revocation](#full-revocation).

### Upgrading a database from before the chain

Only for those coming from a version that did not seal the audit log yet:

1. Back up the database.
2. Turn on the option **before the first start** of the new version: `Audit__Chain__SealExistingOnStartup=true`.
3. Start the API and check that the log has `AUDIT_CHAIN_BACKFILLED` with the expected count.
4. Run the verification and confirm `verified: true`.
5. Turn the option off and restart.

If the new version has already run without the option, it may have sealed new events, and the option no longer has any effect. Stop the API, restore the backup taken before the upgrade and start again from step 2; whatever happened after that backup is lost.

### Compromised Admin credential

1. With another Admin, deactivate the account. Its sessions end immediately.
2. Review that account's audit entries: users, roles, API keys, OIDC apps and rotations.
3. Undo whatever is not recognized. If you cannot be sure how far it went, do the [full revocation](#full-revocation).
4. Reactivate the account only after the person resets the password through the recovery link, which works with the account deactivated. On the first sign-in, they must turn off two-factor authentication and set it up again.

If this is the only Admin, it cannot be deactivated: change the password immediately, which ends the account's sessions, and create a second Admin.

### Full revocation

Signs out every user. In the client, under **Active sessions**, use **Revoke all** and type the word it asks for. Through the API:

```bash
curl -X POST -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{"keepCurrentSession": true}' <api>/api/admin/security/revoke-all-sessions
```

With `keepCurrentSession` set to `true`, only your own API session continues. The operation also increments everyone's `TokenVersion`, ends the OIDC provider cookie (`IdentityHub.Idp`) at its next validation and revokes OpenIddict tokens and authorizations already issued to apps. The apps' JWT access tokens stay valid until they expire (default `Oidc:AccessTokenLifetimeMinutes` = 15), unless the app uses introspection. The API keys of **all** users are revoked in the same transaction, with a single `ApiKeysRevoked` event (reason `all_sessions_revoked`): after that, every integration needs a new key ([details](authentication.md#session-revocation)).

### OIDC provider session and app tokens

The `IdentityHub.Idp` cookie holds the user's identifier, the sign-in time, the `tv` claim (token version) and the `sid` claim (the IdentityHub session that opened the cookie). Each time it is used at `/connect/authorize`, the central validation checks, in a single database query and without cache, whether the account is active, whether `tv` is still the current version and whether the session is still active. Old cookies without `tv` or without `sid` are rejected once after the deploy of these rules.

| Event | API session | `IdentityHub.Idp` cookie | OIDC app tokens / authorizations |
|---|---|---|---|
| Password change or reset | Ended | Rejected (`tv`) | Revoked by subject |
| User deactivation | Ended | Rejected (`tv` + inactive) | Revoked by subject |
| Emergency full revocation | Ended (except the current one if requested) | Rejected (`tv`) | Revoked for everyone |
| Change of role / permissions | The API access token becomes outdated | Rejected (`tv`) | **Not** revoked |
| Change of 2FA | The API access token becomes outdated | Rejected (`tv`) | Access tokens stay valid until they expire; the next refresh fails with `invalid_grant`. Starting the 2FA setup already has this effect on refresh tokens, even if it is not finished |
| Ending one session or the others (`DELETE /api/sessions/...`) | Only the chosen sessions end | Rejected (`sid`) in the ended sessions; those of the others continue | **Not** revoked |
| Session expiry or refresh token reuse | Ended | Rejected (`sid`) | **Not** revoked |
| Signing out in the client | Ended | Deleted (`DELETE /api/oidc/session`) and rejected (`sid`) if someone kept a copy | The app's authorizations remain until the app asks for logout |

Cookies issued before this version need a new sign-in. Without the Data Protection keys in the restore, reset links and the provider cookie stop working.

## Monitoring

### Probes

| Endpoint | Who can see it | Answer |
|---|---|---|
| `GET /health/live` | Everyone | `200` while the process responds. Does not check dependencies |
| `GET /health/ready` | Everyone | `200` with `Healthy` or `Degraded`, `503` with `Unhealthy`. Only the status, without details |
| `GET /api/admin/health` | Admin | Always `200`, with the status, duration and description of each check |

Restart the process based on `live`; decide whether it receives traffic based on `ready`.

| Check | Fails with | Reason |
|---|---|---|
| `database` | `Unhealthy` | The database does not respond |
| `migrations` | `Unhealthy` | There are pending migrations |
| `keys` | `Unhealthy` | The JWT key or an active OIDC key is missing |
| `storage` | `Unhealthy` | The database, OIDC key or Data Protection folder does not accept writes |
| `email` | `Degraded` | The SMTP configuration is incomplete |
| `backup` | `Degraded` | The last backup failed or is twice as old as the configured interval |
| `token-cleanup` | `Degraded` | The last successful cleanup is older than `3 × Cleanup:IntervalHours` (only with `Cleanup:Enabled`) |
| `audit` | `Degraded` | The chain is broken or a write failed in the last hour |

- Each check has at most 3 seconds, and the result is valid for 5 seconds.
- The probes do not count towards the request limit and do not appear in the log.
- `AllowedHosts` applies to them too: send an allowed `Host`, or the answer is `400`.
- The API redirects HTTP to HTTPS. Call the probes over HTTPS or through a [trusted proxy](deployment.md#trusted-proxies) that sends `X-Forwarded-Proto: https`.

### Alerts

The messages below are stable and can be used in alerts:

| Message | Level | What to do |
|---|---|---|
| `AUDIT_WRITE_FAILED` | Error | Check the disk and the database. Critical operations are being refused with `503` |
| `AUDIT_INTEGRITY_BROKEN` | Error | Follow [Suspected audit tampering](#suspected-audit-tampering) |
| `AUDIT_CHAIN_UNSEALED_ROWS` | Warning | Appears at startup, with the count, when the chain already exists and there are entries without a hash. They are not sealed and verification fails. Follow [Suspected audit tampering](#suspected-audit-tampering); there is no command to seal them again |
| `AUDIT_CHAIN_MISSING` | Warning | Appears at startup, with the count, when there are entries and none has a hash. Nothing is sealed and verification fails. It is expected only when upgrading from a version before the chain: follow [Upgrading a database from before the chain](#upgrading-a-database-from-before-the-chain). In any other case, follow [Suspected audit tampering](#suspected-audit-tampering) |
| `AUDIT_CHAIN_BACKFILLED` | Warning | Entries sealed at startup because `Audit:Chain:SealExistingOnStartup` is on. It is expected only once, when upgrading a database from before the chain. In a database that already had a chain, follow [Suspected audit tampering](#suspected-audit-tampering) |
| `AUDIT_CHAIN_SEAL_ENABLED` | Warning | Appears at startup, outside Development, with `Audit:Chain:SealExistingOnStartup` on. Turn it off after the first start |
| `AUDIT_VERIFICATION_FAILED` | Error | The periodic verification could not run |
| `BACKUP_FAILED` | Error | Check the space and permissions of `Backup:Path`. Tries again in 1 hour |
| `BACKUP_DISABLED` | Warning | Appears at startup, outside Development, when backup is off |
| `OIDC_KEY_MAINTENANCE_FAILED` | Error | The daily rotation or removal of OIDC keys failed |
| `OIDC_KEY_FILE_NOT_REMOVED` | Warning | A key no longer in use stayed on disk. Delete the file by hand |
| `SESSION_VALIDATION_FAILED` | Error | The state of the sessions could not be read; requests get `503` |
| `REFRESH_TOKEN_REUSE_DETECTED` | Warning | Refresh token reused outside the grace period. Check the session in the audit log, contact the user and consider a [full revocation](#full-revocation) if you are not sure how far it went |
| `REFRESH_CSRF_REJECTED` | Warning | `refresh-token` or `logout` refused by the [cross-site checks](authentication.md#cross-site-protection), with the `CsrfRule` field (`client_header`, `sec_fetch_site` or `origin`). Spikes of `origin` after a deploy are usually `Cors:Origins` without the client's origin; otherwise, a page on another site trying to use the cookie |
| `REFRESH_COOKIE_CROSS_SITE` | Warning | Appears at startup, outside Development, with `Auth:RefreshCookie:SameSite = None`. Accepted risk; see [Refresh cookie](deployment.md#refresh-cookie) |
| `CLEANUP_FAILED` | Error | The periodic token cleanup failed. Check the disk, the database and the logs; the API stays up |
| `EMAIL_DELIVERY_FAILED` | Error | An email failed after 4 attempts (waiting 1, 5 and 30 s). The message has the kind, the masked recipient and the exception type. Check the SMTP server, the credential and `Email:Smtp:SecurityMode`. The user has to ask again |
| `EMAIL_QUEUE_FULL` | Error | The email queue (1000 messages) is full and the message was discarded; the HTTP response does not change. It points to SMTP being slow or down, or to an abnormal volume of requests |
| `EMAIL_QUEUE_CLOSED` | Warning | An email was requested while the API was shutting down and was not queued |
| `REGISTRATION_ENUMERATION_OPEN` | Warning | Appears at startup, outside Development, with public registration open (`Registration:PublicEnabled = true`) and `Registration:RequireEmailConfirmation = false`: registration reveals whether an email already has an account. Closing registration or turning confirmation on removes the warning |
| `TOTP_KEYS_PROTECTED` | Information | Appears on the first start after the upgrade, with `count` (plaintext TOTP keys that were encrypted) and `failed`. It does not appear on later starts. `failed` greater than zero: check the Data Protection keys |
| `SMTP_SECURITY_MODE_PORT_MISMATCH` | Warning | Appears at startup, outside Development: `StartTls` with port 465, or `SslOnConnect` with 587 or 25. Check the port and the mode |
| `KEYRING_PERMISSIONS_NOT_APPLIED` | Warning | Linux and macOS only (on Windows, Unix permissions do not apply and nothing is logged). The API could not restrict to its own user the folder (`target=directory`, at startup) or the files (`target=files`, at startup and when the sign-in blocking key is recreated) of the Data Protection keys. The message has only the exception type. The API continues; the keys work, but other users of the machine may be able to read them. Check the owner and permissions of `DataProtection:KeysPath` (read-only volume, another owner, a file system without Unix permissions) |
| `LOGIN_THROTTLE_KEY_REGENERATED` | Warning | The key that protects the [sign-in blocking](#sign-in-blocking-table) identifiers existed but could not be read (`reason` is the exception type or `InvalidLength`), and a new one was created. **The counts and blocks in progress start again from zero.** The cause is usually a changed or lost Data Protection key ring; in that case the codes of the authenticator apps also stop working (see [What to save](#what-to-save)). Restoring the key ring together with the database avoids both |
| `API_KEY_USAGE_NOT_RECORDED` | Warning | The last use of an API key could not be written. Authentication goes on normally. The write is tried at most once a minute per key; repeated messages mean the database is unavailable or locked |
| `ACCESS_EXPIRATION_ITEM_FAILED` | Error | A temporary access could not be ended in the sweep; the others go on. The next sweep tries again what was not ended. Check the database and the audit log |
| `ACCESS_EXPIRATION_SWEEP_FAILED` | Error | The whole sweep failed and runs again at the next interval. While it keeps failing, expired temporary accesses stay in effect. Check the database |

None of these messages carries the exception object, its message, the stack, paths or keys: only the stable message and the exception type. The `LogHygieneTests` test fails if a log call in `src/` receives the exception.

`BACKUP_COMPLETED` (Information) confirms each backup. A day without that message also deserves an alert. `CLEANUP_COMPLETED` (Information) confirms each cleanup (counts and duration). An interval without that message, with `Cleanup:Enabled`, degrades `ready`.

Also watch:

- **Spikes of `429`** in `HTTP_REQUEST`: brute force, a client in a loop or a proxy missing from `KnownProxies`, which makes all users share the same limit.
- **Limits per IPv6 prefix.** IPv6 clients are counted by the prefix of `RateLimiting:Ipv6PrefixLength` bits (default `/64`, accepted from `48` to `128`); IPv4 clients, by the whole address. A `/64` is usually a single home or server, which can change address freely inside it, so it counts as one client. The cost: users behind the same `/64` (a corporate or carrier network that hands out addresses from a single prefix) share the limit. If that causes legitimate `429` responses, increase the prefix (for example `/96`) or the limits; lowering it to `/56` or `/48` is stricter on whoever has a larger block, at the cost of more users sharing the same limit.
- **Spikes of `401`** and of `ACCESS_TOKEN_REJECTED` with `session_revoked`: expected after a revocation; otherwise, they may be copied tokens in use.

In E2E, the test API diagnostics also show exit codes above 255 in hexadecimal, for example `exit=3762504530 (0xE0434352)`, which on Windows is an unhandled .NET exception (a port already in use, for example). See [Test API diagnostics](quality.md#test-api-diagnostics).

### Log correlation

Outside Development, each log line is a JSON object, with the time in UTC. Every request generates one `HTTP_REQUEST` line with the method, route, status, duration and `correlationId`. The URL, the query string, the headers and the body are never logged.

- The client sends one `X-Correlation-Id` per request, and the API returns it in the response header and in `correlationId` on errors. A missing or invalid value is replaced.
- On a server error, the user sees a **support code**. That is the `correlationId`.
- Search for it to see every line of that request. The scopes also have `TraceId`, `UserId` and `SessionId` (the first 8 characters).

## Observability

The API can send metrics and traces to an OpenTelemetry collector over OTLP. Telemetry is **off** by default. When on, it only sends data: it creates no `/metrics` or other endpoint, does not change routes, responses or headers, and a collector that is down does not affect requests or health checks (there is no health check for the collector). Logs still go out only through `ILogger`, as described in [Log correlation](#log-correlation).

### How to turn it on

| Key | Default | Production |
|---|---|---|
| `Telemetry:Enabled` | `false` | `true` |
| `Telemetry:ServiceName` | `identityhub-api` | Keep it, or the name used in your dashboards |
| `Telemetry:Otlp:Endpoint` | empty | `https` URL of the collector, for example `https://otel.example.com:4318` |
| `Telemetry:Otlp:Protocol` | `HttpProtobuf` | `HttpProtobuf` (port 4318) or `Grpc` (port 4317) |
| `Telemetry:Otlp:AllowInsecureEndpoint` | `false` | `false` |
| `Telemetry:TraceSampleRatio` | `0.1` | From `0` to `1`. `0.1` keeps 1 trace in every 10 |
| `Telemetry:MetricExportIntervalSeconds` | `60` | From `5` to `300` |

- **Address.** Give the collector's base address. With `HttpProtobuf`, the API adds `/v1/traces` and `/v1/metrics`, keeping a base path (a collector behind a proxy, such as `https://proxy/otlp`). An address that already ends in `/v1/traces` or `/v1/metrics` is reduced to the base. With `Grpc`, the address is used as it is.
- **HTTPS.** Outside Development, the address must be `https`. The exception is a local collector (`localhost`, `127.0.0.1`, `::1`, `*.localhost`, `*.local`, the same local host rule as the rest of the validation), accepted over `http` in any environment. `AllowInsecureEndpoint = true` allows `http` for a remote collector and logs the `TELEMETRY_INSECURE_ENDPOINT` warning at startup, without the address.
- **Collector credentials.** Provider API keys go in the standard environment variable `OTEL_EXPORTER_OTLP_HEADERS` (`name=value`, several separated by commas) or in user-secrets, never in `appsettings`. The API does not log that value. An address with a user and password in the URL is refused.
- **Validation.** A missing or invalid address, an unknown protocol, or a sampling ratio or interval out of range prevents startup, like the other configuration rules. With `Telemetry:Enabled = false`, nothing is validated and the SDK is not registered.
- **Resource.** Each signal carries `service.name`, `service.version` (the assembly version, without the commit hash) and `deployment.environment`. No machine name or other host attribute.
- **Sampling.** `ParentBased(TraceIdRatioBased(TraceSampleRatio))`: if the caller has already decided (`traceparent` header), the decision is kept.

### Metrics

The project's own instruments, in the `IdentityHub` meter:

| Instrument | Type | Tags | What it shows |
|---|---|---|---|
| `identityhub.auth.logins` | Counter | `result`: `success`, `invalid_credentials`, `inactive`, `locked`, `two_factor_required`, `email_not_confirmed` | Final result of each `POST /api/auth/login`. An unknown email counts as `invalid_credentials` |
| `identityhub.auth.login.duration` | Histogram (s) | `result` | Duration of the sign-in use case |
| `identityhub.auth.refresh` | Counter | `result`: `success`, `expired`, `invalid`, `reused`, `unavailable`, `csrf_rejected` | One measurement per refresh request. `invalid` includes an unknown token, a revoked token and an inactive user. `csrf_rejected` counts the `refresh-token` and `logout` requests refused by the cross-site checks. A request without a cookie (`refresh_token_missing`) is not measured |
| `identityhub.auth.lockouts` | Counter | — | Blocks started after wrong attempts (password or code), per identifier and connection. Does not identify the account or the IP |
| `identityhub.auth.unknown_account_audit_suppressed` | Counter | — | Failed sign-ins with an unknown account left out of the audit log after the ceiling per connection (includes the one that generated `security.login_flood_detected`). Does not reveal the identifier or the IP |
| `identityhub.auth.two_factor_failures` | Counter | — | Wrong two-factor or recovery codes, at sign-in and on the routes that ask for the code |
| `identityhub.auth.password_changes` | Counter | `source`: `change`, `reset` | Completed changes and resets |
| `identityhub.security.refresh_reuse_detected` | Counter | — | Refresh token reused outside the grace period (session revoked) |
| `identityhub.security.privilege_escalation_blocked` | Counter | `operation`: `grant_permissions`, `modify_admin_account`, `approve_access_request`, `set_user_status`, `remove_user_role`, `remove_role_permissions`, `make_role_requestable`, `delete_role`, `change_public_role`, `reset_two_factor` | Operations denied by the privilege policy |
| `identityhub.security.api_keys_revoked` | Counter | `reason`: `password_changed`, `password_reset`, `all_sessions_revoked`, `user_deactivated`, `two_factor_reset` | API keys revoked together with other credentials |
| `identityhub.access_requests` | Counter | `event`: `created`, `approved`, `denied`, `cancelled`, `revoked`, `expired` | Transitions of temporary access requests |
| `identityhub.audit.write_failures` | Counter | — | Audit events that were not written |
| `identityhub.audit.integrity_broken` | Counter | — | Verifications that found the chain broken |
| `identityhub.audit.write.duration` | Histogram (s) | — | Duration of each audited transaction, including the wait for the chain lock |
| `identityhub.email.queue.length` | Gauge | — | Emails waiting in the queue |
| `identityhub.email.delivery_failures` | Counter | — | Emails discarded after the last attempt |
| `identityhub.email.queue_full` | Counter | — | Emails refused because the queue was full |
| `identityhub.backup.runs` | Counter | `result`: `success`, `failure` | Each backup run (scheduled or through the endpoint) |
| `identityhub.backup.last_success_age` | Gauge (s) | — | Age of the last successful backup. No value with backup off or before the first one |
| `identityhub.cleanup.runs` | Counter | `result`: `success`, `failure` | Each token cleanup. A failure only in the OIDC part counts as `failure` |
| `identityhub.cleanup.deleted` | Counter | `kind`: `refresh_tokens`, `oidc` | Items removed by the cleanup |

The meters of .NET itself are exported too, without extra instrumentation:

| Meter | What it is for |
|---|---|
| `Microsoft.AspNetCore.Hosting` | `http.server.request.duration` by route, method and status: latency and `5xx` rate |
| `Microsoft.AspNetCore.RateLimiting` | `aspnetcore.rate_limiting.requests`, by policy. An `aspnetcore.rate_limiting.result` other than `acquired` is a rejection (`429`) |
| `Microsoft.AspNetCore.Authentication` | Authentications and challenges by scheme |
| `Microsoft.AspNetCore.Server.Kestrel` | Open connections and duration |
| `System.Net.Http` | Outgoing calls, such as the AI assistant's |
| `System.Runtime` | Memory, GC, threads and CPU |

### Spans

| Span | Where | Own tags |
|---|---|---|
| HTTP request | ASP.NET Core instrumentation | `identityhub.correlation_id`, the same `correlationId` as in the logs and the `ProblemDetails` |
| Outgoing HTTP call | `HttpClient` instrumentation | The package's defaults |
| `auth.refresh` | Token refresh | Result |
| `audit.write` | Audited transaction | Result and error code |
| `audit.verify` | Chain verification (periodic or through the endpoint) | `identityhub.audit.checked` |
| `email.send` | Delivery of an email by the queue | `identityhub.email.kind`, `identityhub.email.attempts` |
| `cleanup.run` | Token cleanup | `identityhub.cleanup.refresh_tokens`, `identityhub.cleanup.oidc` |
| `backup.run` | SQLite backup | Result |
| `oidc_keys.maintenance` | Daily rotation and removal of OIDC keys | Result |
| `access_requests.expire` | Expiry of temporary accesses | `identityhub.access_requests.expired` |

- Every span of the project carries `identityhub.result` (`ok` or `error`). On a failure, the status is `Error` without a description, with the stable code in `identityhub.error_code` or the exception type in `error.type`. The exception message is never recorded.
- Database queries do not become spans (there is no EF Core instrumentation, which would record the SQL).
- These do not generate a trace: `/health/live`, `/health/ready`, CORS preflight (`OPTIONS` with `Access-Control-Request-Method`) and service worker requests (`Service-Worker` header, `ngsw.json`, `ngsw-worker.js`).
- Redaction on requests, with `OpenTelemetry.Instrumentation.AspNetCore` 1.22.0: `RecordException = false`, and `EnrichWithHttpRequest` removes `url.query`, `user_agent.original`, `client.address` and `client.port`. On outgoing calls, with `OpenTelemetry.Instrumentation.Http` 1.20.2: `RecordException = false`, and the query string in `url.full` is redacted by the package's default.

### Recommended alerts

The numbers are starting points. Calibrate each one against the real baseline, after a few weeks in production.

| Instrument | Suggested condition | What to do |
|---|---|---|
| `identityhub.audit.write_failures` | Any increase (critical) | Same as `AUDIT_WRITE_FAILED`: check the disk and the database. Critical operations are being refused with `503` |
| `identityhub.audit.integrity_broken` | Any increase (critical) | Follow [Suspected audit tampering](#suspected-audit-tampering) |
| `identityhub.security.refresh_reuse_detected` | More than 3 times the hourly average of the last 7 days | Same as `REFRESH_TOKEN_REUSE_DETECTED`: check the sessions in the audit log and consider a [full revocation](#full-revocation) |
| `identityhub.backup.last_success_age` | Above `2 × Backup:IntervalHours × 3600`, or no value with backup on | Same as `BACKUP_FAILED`: space and permissions of `Backup:Path` |
| `identityhub.email.queue_full` | Any increase | Same as `EMAIL_QUEUE_FULL`: SMTP slow or down, or an abnormal volume of requests |
| `identityhub.email.delivery_failures` | More than 5 in 15 minutes | Same as `EMAIL_DELIVERY_FAILED`: SMTP server, credential and `Email:Smtp:SecurityMode` |
| `identityhub.email.queue.length` | Above 500 for 10 minutes | The queue is not being emptied; look at SMTP before it fills up |
| `identityhub.cleanup.runs{result=failure}` | Two failed runs in a row | Same as `CLEANUP_FAILED`: disk, database and logs |
| `identityhub.auth.logins{result=invalid_credentials}` or `{result=locked}`, and `identityhub.auth.lockouts` | More than 3 times the average for the same time in the previous week, for 15 minutes | Sign of brute force or credential stuffing. See the `LoginFailed` and `LoginBlocked` events in the audit log and the `429` responses below (`login_temporarily_blocked` is the block per identifier and connection) |
| `identityhub.auth.unknown_account_audit_suppressed` | Any increase sustained for 15 minutes | Flood of sign-ins with unknown accounts. See the `LoginBlocked` events with `security.login_flood_detected` (the connection's IP is in the event) and the `429` responses of the limit per connection |
| `identityhub.security.privilege_escalation_blocked` | Any increase | In the audit log, see the `PrivilegeEscalationBlocked` and `AdminAccountProtected` events and who caused them |
| `identityhub.auth.refresh{result=unavailable}` | Any increase | The audit log refused the revocation of a reuse. Same action as `AUDIT_WRITE_FAILED` |
| `aspnetcore.rate_limiting.requests` with a result other than `acquired` | More than 5% of requests for 10 minutes | Same analysis as the [spikes of `429`](#alerts): brute force, a client in a loop or a proxy missing from `KnownProxies` |
| `http.server.request.duration` with `http.response.status_code` ≥ 500 | More than 1% of requests for 5 minutes | Search the logs for the `correlationId` of the errors. A span with `identityhub.correlation_id` leads to the trace |

### Checking locally without a collector

The project's own instruments exist even with `Telemetry:Enabled = false`. To see them without a collector, use the external tool [`dotnet-counters`](https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters), which is not part of the project:

```bash
dotnet-counters monitor --name IdentityHub.Api --counters IdentityHub
```

To test the export, start a local collector and use `Telemetry:Otlp:Endpoint = http://localhost:4318`. The collector and the dashboards belong to whoever operates the system: the project ships neither, and [`compose.yaml`](deployment.md#docker) starts only the API and the client, for local use.

### Privacy

Telemetry **never** contains: an email, a name, a user or session id, an IP address, a user agent, a token, a hash, a key, a password, request bodies or headers (including `Authorization`), a query string, SQL text or an exception message.

- Metric tags accept only the keys `result`, `source`, `operation`, `kind`, `event` and `reason`, with fixed values from the code. A test fails if another key appears, or a value with `@`, an IP address or a GUID.
- The correlation id appears only in traces, never in metrics. It is generated by the API or sent by the client, accepted only with letters, numbers, `_`, `.` and `-`, up to 64 characters.

### Stable logs and metrics

| Message | Instrument | Where it is counted |
|---|---|---|
| `AUDIT_WRITE_FAILED` | `identityhub.audit.write_failures` | `AuditFailureReporter.Report`, the only source of the message (standalone write, audited transaction and timeout waiting for the lock) |
| `AUDIT_INTEGRITY_BROKEN` | `identityhub.audit.integrity_broken` | `AuditIntegrityVerifier.VerifyAsync` |
| `BACKUP_FAILED` | `identityhub.backup.runs{result=failure}` | `SqliteBackupService.RunAsync`. The same message, when reading the last backup at startup, is not a run and does not count |
| `BACKUP_COMPLETED` | `identityhub.backup.runs{result=success}` | `SqliteBackupService.RunAsync` |
| `REFRESH_TOKEN_REUSE_DETECTED` | `identityhub.security.refresh_reuse_detected` | `RefreshTokenReuseProtector.ConfirmAsync`, after the audited revocation |
| `REFRESH_CSRF_REJECTED` | `identityhub.auth.refresh{result=csrf_rejected}` | `CookieCsrfGuard`, before reading the cookie |
| `CLEANUP_COMPLETED` | `identityhub.cleanup.runs`, `identityhub.cleanup.deleted` | `TokenCleanupHostedService.RunOnceAsync`, once per run |
| `CLEANUP_FAILED` | `identityhub.cleanup.runs{result=failure}` | `TokenCleanupHostedService.RunOnceAsync`, once per run |
| `EMAIL_DELIVERY_FAILED` | `identityhub.email.delivery_failures` | `EmailDispatchService`, once per email, after the last attempt. Retries do not count |
| `EMAIL_QUEUE_FULL` | `identityhub.email.queue_full` | `EmailQueue.Enqueue` |
| `LOGIN_UNKNOWN_ACCOUNT_AUDIT_SUPPRESSED` | `identityhub.auth.unknown_account_audit_suppressed` | `LoginCommandHandler`. The message is logged once per connection and window; the counter adds up every event left out |
| `LOGIN_THROTTLE_CAPACITY_REACHED` | — | `LoginThrottleService`, at most once per window per instance |
| `LOGIN_AUDIT_COUNTER_FAILED` | — | `LoginCommandHandler`, when the counter per connection could not be written. Only the exception type |

## Backup and restore

### What to save

| Item | How |
|---|---|
| Database | The API's automatic backup |
| OIDC key folder, with `keys.json` | Its own copy, encrypted and separate from the database copy |
| Data Protection key folder (`DataProtection:KeysPath`, default `keys/dataprotection`) | Its own copy, encrypted and separate from the database copy |
| Secrets (`Jwt`, `Audit`, SMTP, AI, Data Protection certificate password) | Secrets vault |
| Avatars (`Storage:AvatarsPath`) | Copy of the folder |

**The database backup does not replace the others.** Without the OIDC keys, the tokens already issued to apps stop working. Without the Data Protection keys, password reset links and OIDC provider cookies stop working after the restore, and the codes of the authenticator apps are no longer accepted (the TOTP keys are encrypted with them; only the recovery codes work). **Back up the database and the Data Protection keys together and restore both together.** Without the integrity key, current and previous ones, the restored audit log cannot be verified. Do not keep these keys next to the database backup: it contains personal data, password hashes and the 2FA secrets.

### Configuration

| Key | Default | Rule |
|---|---|---|
| `Backup:Enabled` | `false` | Turns on the automatic backup and the endpoint |
| `Backup:Path` | empty | Required and writable when backup is on |
| `Backup:IntervalHours` | `24` | From 1 to 720 |
| `Backup:Retain` | `7` | From 1 to 1000 files |

The copy is made while the API is in use, goes through `PRAGMA integrity_check` and only then gets its final name, `identityhub-<UTC date and time>.db`. The oldest ones beyond `Retain` are deleted. Send the files to another machine: a backup on the same disk does not protect against losing that disk.

`POST /api/admin/backups` creates a backup right away (1 every 5 minutes per Admin) and counts towards the retention. There is no endpoint to download or restore one.

### Verify

```bash
sqlite3 <backup> "PRAGMA integrity_check; SELECT COUNT(*) FROM AspNetUsers;"
```

The expected result is `ok` and the number of users.

### Restore

1. Stop the API.
2. Move the current database and the `-wal` and `-shm` files, if they exist, to another folder. Do not delete them.
3. Copy the backup to the path in `ConnectionStrings:Default`, with write permission for the API account.
4. Confirm that the integrity keys in use on the date of the backup are configured.
5. Start the API and wait for `/health/ready`.
6. Do the [full revocation](#full-revocation): sessions ended after the backup exist again in the restored database.
7. Verify the audit log and redo whatever happened after the backup and still matters: deactivated accounts, removed roles, changed passwords and revoked API keys.

### Periodic test

Every three months, and after changing the infrastructure, restore the most recent backup into a temporary database, on another machine. Compare the number of users, run the audit verification and delete the copy. Write down how long it took: that is your real recovery time.

## Token retention

The `TokenCleanupHostedService` task periodically removes what is no longer useful for authentication. It is configured under `Cleanup` (default: on, every 24 hours):

| Key | Default | What it controls |
|---|---|---|
| `Enabled` | `true` | Outside Development, the API refuses to start with `false` |
| `IntervalHours` | `24` | Interval between runs |
| `RefreshTokenRetentionDays` | `30` | Removes refresh tokens whose expiry **or** revocation is older than this. **Active** tokens are never removed. The same period limits how long an already replaced token can still be recognized by [reuse detection](authentication.md) |
| `OidcRetentionDays` | `14` | Limit passed to OpenIddict's `PruneAsync` for tokens and authorizations |
| `BatchSize` | `1000` | Batch size when removing refresh tokens |

**Not removed:** the audit log (immutable) is outside this cleanup. The IP and user agent of refresh tokens are personal data kept only for the period above; after the removal, they disappear with the row.

## Sign-in blocking table

`LoginThrottles` holds the [sign-in blocking](authentication.md#sign-in-blocking) counters: one row per identifier and connection with recent failures, and one row per connection for the audit ceiling of unknown accounts. It has only HMAC hashes, never the identifier or the IP.

| Key (`Auth:LoginThrottle`) | Default | What it is for |
|---|---|---|
| `UnknownAccountAuditLimit` | `5` (from 1 to 1000) | How many failures with an unknown account, per connection and per `Window`, become `LoginFailed` in the audit log. The next one writes a single `LoginBlocked` with `security.login_flood_detected`; the rest only count in `identityhub.auth.unknown_account_audit_suppressed` |
| `MaxEntries` | `20000` (from 1000 to 10000000) | Ceiling of rows in the table. Above it, the oldest rows without an active block leave first; a row with an active block never leaves |

**Expected size.** In normal use, the table has about one row per identifier and connection pair with a failure in the last 15 minutes, plus one per connection with a failure. The opportunistic cleanup (at most 200 rows per minute per instance) and the periodic cleanup remove the rest. Measured on 2026-12-22: 600 sign-ins with random emails, each from a different /64, created 1200 rows (600 for identifiers and 600 for connections) and added about 180 KB to the database compared with the 600 rows from before this change, that is, about 0.3 KB per row. At the default ceiling, the table is close to 6 MB.

**Warnings.**

- `LOGIN_UNKNOWN_ACCOUNT_AUDIT_SUPPRESSED limit=… windowMinutes=…`: a connection went past the audit ceiling. It is expected during scans and dictionary attacks. It has no identifier, IP or key; the IP is in the `security.login_flood_detected` event of the audit log.
- `LOGIN_THROTTLE_CAPACITY_REACHED maxEntries=…`: every row has an active block and new failures are no longer counted until one expires. The request limit per connection still applies. If it appears outside an attack, raise `MaxEntries`.

**Old events.** `LoginFailed`, `PasswordResetRequested` and `PasswordReset` events written before this change keep the identifier as it was typed: the HMAC chain of the audit log does not allow events to be rewritten or deleted. In production, they stay in the audit log, which has no cleanup. In development, to start without them, delete the SQLite file (with `-wal` and `-shm`) and start the API again: the database is recreated empty.

## Known limitations

- **A single instance.** The audit order, the request limits, the session cache and the state of the checks are in the process memory. See [Retention and limitations](administration.md#retention-and-limitations).
- **SQLite.** There is one writer at a time and the database is on the API's disk. It serves a moderate volume well; beyond that, another database is needed.
- **Metrics and traces only through OTLP export.** There is no scrape endpoint and there are no ready-made dashboards, and logs are not exported through OpenTelemetry. See [Observability](#observability).
- **JWT and integrity key rotation requires a restart.** Only the OIDC keys are changed while the API is in use.
- **What happens between two backups can be lost.** There is no replica and no recovery to a specific point in time.
- **The email queue is in memory.** On a normal shutdown, the API tries to deliver what is left for up to 10 seconds. If the process dies (crash, `kill -9`, out of memory) or the time runs out, the emails still in the queue are lost without an individual record, and the user has to ask again (forgot password or resend confirmation).
