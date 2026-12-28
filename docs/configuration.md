# Configuration

[← Back to the README](../README.md)

Settings, secrets, the first Admin and request limits.

- [Configuration and secrets](#configuration-and-secrets)
  - [Required settings](#required-settings)
  - [Generating the JWT key](#generating-the-jwt-key)
  - [Audit integrity key](#audit-integrity-key)
  - [Settings by section](#settings-by-section)
- [Admin first access](#admin-first-access)
- [Request limits](#request-limits)

## Configuration and secrets

Settings live in `IdentityHubServer/src/IdentityHub.Api/appsettings.json`, with overrides in `appsettings.Development.json` and `appsettings.Production.json`. Secrets never go in those files: use [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) in development and environment variables or a secret vault elsewhere (`Section__Key`, for example `Jwt__Key`).

The API validates its configuration before accepting requests. If something is missing or unsafe, it stops and lists every problem at once, naming only the key and the broken rule, never the value.

> [!WARNING]
> Earlier versions of this repository had a JWT key and an Admin password in `appsettings.json`. They are still in the Git history and must be considered **compromised**. Generate new values (the API refuses to start with the old ones) and rotate them in every environment that ever used them. Changing the JWT key invalidates all access tokens signed with the old one.

### Required settings

| Key | Required in | Example |
|---|---|---|
| `Jwt:Key` | All environments. At least 32 bytes and 12 distinct characters, without placeholder text | `<generated key>` |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:AccessTokenMinutes` | All environments (defaults provided; minutes from 1 to 1440) | `IdentityHub`, `IdentityHub.Client`, `15` |
| `SeedAdmin:Email`, `SeedAdmin:Password` | All environments, only while the database has no Admin | `<email>`, `<strong password>` |
| `Oidc:Issuer` | All environments (default only suits development) | `https://id.example.com` |
| `Backup:Path` | All environments, when `Backup:Enabled` is `true`. Must be a writable folder | `/var/backups/identityhub` |
| `Audit:IntegrityKey` | Outside Development. Same strength rules as `Jwt:Key`; use a different value | `<generated key>` |
| `Ai:ApiKey` | All environments, when `Ai:Provider` is not `Disabled` | `<api key>` |
| `Email:Provider`, `Email:Host`, `Email:Port`, `Email:FromAddress` | Outside Development | `Smtp`, `smtp.example.com`, `587`, `no-reply@example.com` |
| `Email:Smtp:SecurityMode` | All environments (default `StartTls`; `None` only in Development) | `StartTls`, `SslOnConnect` |
| `Email:Username`, `Email:Password` | When the SMTP server requires sign-in | `<username>`, `<password>` |
| `AllowedHosts` | Outside Development. Host names separated by `;`, without `*`, empty or local entries; `*.example.com` is accepted | `id.example.com` |
| `App:ClientBaseUrl`, `Oidc:LoginUiUrl` | Outside Development. `https` on a non-local host | `https://app.example.com` |
| `RateLimiting:Enabled` | Must be `true` outside Development | `true` |
| `Cors:Origins` | Outside Development | `https://app.example.com` |

Secrets for development, run from `IdentityHubServer/src/IdentityHub.Api`:

```bash
dotnet user-secrets set "Jwt:Key" "<generated key>"
dotnet user-secrets set "SeedAdmin:Email" "<email>"
dotnet user-secrets set "SeedAdmin:Password" "<strong password>"
```

### Generating the JWT key

PowerShell 7 or later:

```powershell
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

Or with OpenSSL (included in Git Bash):

```bash
openssl rand -base64 48
```

Use a different key in each environment. To replace a key without signing anyone out, keep the old one in `Jwt:PreviousKeys` for a while: see [key rotation](operations.md#jwt-key).

### Audit integrity key

`Audit:IntegrityKey` seals the [audit log](administration.md#integrity). Generate it with the same command as the JWT key, but use another value:

```bash
dotnet user-secrets set "Audit:IntegrityKey" "<key>"
```

In production, use the `Audit__IntegrityKey` environment variable. In Development it is optional: when empty, a key is derived from `Jwt:Key`. Store it safely. To change it, give the new key another `Audit:IntegrityKeyId` and keep the old one in `Audit:PreviousIntegrityKeys`, or the entries sealed with it fail the integrity check. See [the steps](operations.md#audit-integrity-key).

### Settings by section

| Section | Purpose | Details |
|---|---|---|
| `Jwt` | Signing key and its identifier (`KeyId`, up to 32 letters, digits, `-` or `_`), keys that only validate (`PreviousKeys`, each with `KeyId` and `Key`), issuer, audience and token lifetimes | [Generating the JWT key](#generating-the-jwt-key) |
| `SeedAdmin` | First Admin account | [Admin first access](#admin-first-access) |
| `Registration` | Whether anyone can register (`PublicEnabled`; when unset, `true` in Development and `false` elsewhere), roles a person can choose when registering (`SelfAssignableRoles`) and whether new accounts must confirm their email (`RequireEmailConfirmation`, default `false`) | [Public registration](authentication.md#public-registration), [Email confirmation](authentication.md#email-confirmation) |
| `Auth:LoginThrottle` | Sign-in blocking per identifier and connection (`MaxFailures`, `Window`, `LockDurations`, `ResetAfter`) | [Sign-in blocking](authentication.md#sign-in-blocking) |
| `RateLimiting` | Limits per policy and the IPv6 prefix used to count (`Ipv6PrefixLength`) | [Request limits](#request-limits) |
| `App` | Client app URL used in password reset and confirmation links (`ClientBaseUrl`) | [Production](deployment.md#production) |
| `Email` | Delivery of password reset and confirmation emails (`Log` or `Smtp`) and the SMTP channel security (`Smtp:SecurityMode`) | [Email delivery](authentication.md#email-delivery), [SMTP security](deployment.md#smtp-security) |
| `SessionValidation` | Check of the session on each request (`Enabled`, `CacheSeconds`) | [Session revocation](authentication.md#session-revocation) |
| `TwoFactor` | Issuer name shown in authenticator apps | [Two-factor authentication](authentication.md#two-factor-authentication) |
| `Audit` | Integrity key and its identifier (`IntegrityKeyId`), old keys (`PreviousIntegrityKeys`), interval between checks (`VerifyIntervalMinutes`) and maximum wait to write an entry (`ChainLockTimeoutSeconds`), and the days a text search without a start date covers (`SearchDefaultWindowDays`, 30 by default, 1 to 365). `Chain:SealExistingOnStartup` (default `false`) seals the entries of a database from before the chain, only for that upgrade | [Integrity](administration.md#integrity), [Upgrading](administration.md#upgrading-from-a-version-without-the-chain) |
| `AccessRequests` | Temporary access limits | [Temporary access](access-control.md#temporary-access-just-in-time) |
| `Ai` | AI assistant provider, model and limits | [AI assistant](administration.md#ai-assistant) |
| `Oidc` | OpenID Connect issuer, keys and token lifetimes | [OIDC configuration](openid-connect.md#provider-configuration) |
| `DataProtection` | Persisted ASP.NET Data Protection keys (`KeysPath`, `ApplicationName`, `KeyLifetimeDays`, `ProtectionMode`, certificate or DPAPI) | [Deployment](deployment.md#data-protection-keys) |
| `Backup` | Automatic database backups (`Enabled`, `Path`, `IntervalHours`, `Retain`) | [Backup and restore](operations.md#backup-and-restore) |
| `Storage` | Folder for profile pictures | [Profile picture](client-app.md#profile-picture) |
| `Cors` | Origins allowed to call the API | [Production](deployment.md#production) |
| `ForwardedHeaders` | Reverse proxies trusted to report the client IP | [Client IP address](deployment.md#client-ip-address) |

## Admin first access

When the database has no Admin, the API creates one on startup from `SeedAdmin:Email` and `SeedAdmin:Password`. The password must have at least 8 characters, with an uppercase letter, a lowercase letter and a digit.

1. Sign in with those credentials. The client app opens the **Change password** screen.
2. Choose a new password. Until then, every other call of this account returns `403` with the code `password_change_required`; only changing the password, signing out and reading `GET /api/users/me` work.
3. All sessions end. Sign in again with the new password.

Once an Admin exists, `SeedAdmin:Email` and `SeedAdmin:Password` are no longer read and can be removed from the environment. `SeedAdmin:RequirePasswordChange` can be `false` only in Development. The creation is recorded in the audit log as `AdminBootstrapCreated`.

> [!NOTE]
> Development databases created by earlier versions keep their Admin with the old, published password. Delete `IdentityHubServer/src/IdentityHub.Api/app.db` to start over, or sign in and change that password.

## Request limits

Requests are limited per IP address, user or API key. "IP" means the client partition: a full IPv4 address (IPv4 received over IPv6 counts as IPv4), or the IPv6 network prefix of `RateLimiting:Ipv6PrefixLength` bits (default `64`, allowed `48`–`128`). The same key is used by every IP policy and by `GlobalAnonymous`; requests without an address share the `unknown` partition.

| Policy (`RateLimiting:<Policy>`) | Applies to | Default | Counted by |
|---|---|---|---|
| `GlobalAnonymous` | Every request without an API key | 300 per minute | IP |
| `Register` | `register`, and `registration-roles` with `registration-options` (the two reads share one counter, separate from `register`) | 5 per 10 minutes | IP |
| `Login` | `login` | 10 per minute | IP |
| `RefreshToken` | `refresh-token` | 30 per minute | IP |
| `ChangePassword` | `change-password` | 5 per 15 minutes | User |
| `PasswordReset` | `forgot-password`, `reset-password` | 5 per minute | IP |
| `ConfirmEmail` | `confirm-email` | 10 per minute | IP |
| `ResendConfirmation` | `resend-confirmation` | 3 per 10 minutes | IP |
| `TwoFactor` | `login/two-factor`, `two-factor/enable` | 5 per minute | IP |
| `ConnectToken` | `/connect/token` | 30 per minute | IP |

Each policy has `PermitLimit` and `WindowSeconds`, for example `RateLimiting__Login__PermitLimit=20`. `RateLimiting:Enabled` turns these policies on or off; outside Development the API does not start with `false`. These limits are fixed in code: API keys (60 per minute per key), the assistant, temporary access and profile picture (10 per minute per user), the audit integrity check (2 per minute per user), OIDC key rotation (1 per minute per user), manual backups (1 per 5 minutes per user) and the revocation of all sessions (1 per 10 minutes per user). Health checks are not limited.

Above the limit, the API answers `429` with a `Retry-After` header (seconds to wait) and this body:

```json
{
  "status": 429,
  "code": "rate_limited"
}
```

Counters are kept in memory, so each API instance counts on its own.
