# Deployment

[← Back to the README](../README.md)

HTTPS, production rules, reverse proxies, probes and how releases are cut and installed. For the steps of a deploy, a rollback or an incident, see the [operations runbook](operations.md).

- [Requirements](#requirements)
- [Docker](#docker)
- [HTTPS](#https)
  - [In development](#in-development)
  - [In production](#in-production)
    - [Client IP address](#client-ip-address)
- [Client runtime configuration](#client-runtime-configuration)
  - [Refresh cookie](#refresh-cookie)
- [Client security headers](#client-security-headers)
- [Production](#production)
  - [Trusted proxies](#trusted-proxies)
  - [Server header](#server-header)
  - [Health checks](#health-checks)
- [Releases and deployment](#releases-and-deployment)

## Requirements

- **.NET 10 SDK**, the latest `10.0.x` patch. CI installs `10.0.x` too. The repository has no `global.json`, by choice, so a machine with a newer SDK also builds it; to reproduce CI exactly, use a `10.0.x` SDK. The API runs on the ASP.NET Core 10 runtime.
- **Node.js** 22.22.3+, 24.15+ or 26+ with npm, only to build the client.
- **Locked restores.** NuGet packages are restored from the versioned `packages.lock.json` of each project, and the client from `package-lock.json` with `npm ci`. Build from a clean checkout with `dotnet restore --locked-mode` and `npm ci`, so the published artifacts use exactly the versions that passed CI.

## Docker

`compose.yaml` runs the whole project on your machine, with only Docker and Compose installed. It is for **local use**: the API runs as `Development`, over plain HTTP, behind an nginx that serves the client and proxies the API. Only nginx is published, on `127.0.0.1`.

### Variables

| Variable | Required | Value |
|---|---|---|
| `IDENTITYHUB_JWT_KEY` | Yes | JWT signing key, for example from `openssl rand -base64 48` ([rules](configuration.md#generating-the-jwt-key)) |
| `IDENTITYHUB_ADMIN_EMAIL` | Yes | Email of the first Admin |
| `IDENTITYHUB_ADMIN_PASSWORD` | Yes | Its initial password: 8 or more characters, with an uppercase letter, a lowercase letter and a digit |
| `IDENTITYHUB_PORT` | No | Port on `127.0.0.1`. Default `8080` |
| `IDENTITYHUB_PUBLIC_REGISTRATION` | No | `true` lets anyone who opens the page create an account. Default `false` |

Export them in the shell, or put them in a `.env` file next to `compose.yaml` (ignored by Git; never commit it). Every `docker compose` command needs the required ones, including `logs` and `down`, so the file is the practical choice. Keep the same JWT key between starts. The Admin variables are used only while the database has no Admin.

### Start, stop and logs

```bash
docker compose up --build -d
docker compose ps
docker compose logs -f api
docker compose down
```

Open `http://localhost:8080`, or the port you chose. Use `localhost`, not `127.0.0.1`: the API accepts only that host name. The first sign-in requires a password change. Swagger is at `http://localhost:8080/swagger/index.html`.

No email is sent (`Email__Provider=Log`). Password reset links appear in `docker compose logs api`.

### Data

| Volume | Mounted at | Holds |
|---|---|---|
| `db` | `/data/db` | SQLite database |
| `keys` | `/data/keys` | OIDC signing and encryption keys, and the Data Protection key ring |
| `uploads` | `/data/uploads` | Avatars |

`docker compose down` keeps the volumes. **`docker compose down -v` deletes them, and all data with them.**

The database and the keys are backed up and restored **together** ([why](#data-protection-keys)). With the API stopped, save all three volumes to one archive outside the repository.

> [!WARNING]
> **Run these commands in bash** (Linux, macOS, WSL or Git Bash), not in Windows PowerShell 5.1 or `cmd`. PowerShell 5.1 re-encodes what goes through `>` and corrupts the archive without an error. In Git Bash, run `export MSYS_NO_PATHCONV=1` first, or it turns `/data` into a Windows path.

```bash
docker compose stop api
docker compose run --rm --no-deps -T --entrypoint tar api -C /data -cf - . > ../identityhub-data.tar
docker compose start api
```

**Check the archive** right after the backup, and again before a restore:

```bash
tar -tf ../identityhub-data.tar | head
```

It must list folders such as `./db/`, `./keys/` and `./uploads/`. If it prints an error or nothing, the archive is useless: make the backup again and do not go on.

To restore, start from empty volumes. The first command **deletes the current data**, so run it only after the check above:

```bash
docker compose down -v
docker compose run --rm --no-deps -T --entrypoint tar api -C /data -xf - < ../identityhub-data.tar
docker compose up -d
```

The archive holds private keys and personal data: protect it.

### Limits

- **OpenID Connect does not work.** The provider rejects plain HTTP, so applications cannot sign in through this stack.
- **Not for production.** There is no TLS, the data protection keys are stored unencrypted and no backup is scheduled. For a real installation, follow [Production](#production).
- **One API container.** Do not scale it ([why](administration.md#retention-and-limitations)).
- **Public registration is closed.** The Admin creates the accounts; set `IDENTITYHUB_PUBLIC_REGISTRATION=true` to open it. The API still runs as `Development`, so Swagger is published and password reset links are written to the log.
- **Fixed network.** The API trusts `X-Forwarded-For` only from nginx, at `10.213.47.10`. If `10.213.47.0/24` is already in use on your machine, change the subnet, the range and both addresses in `compose.yaml`. If the project's network already exists from an earlier version, run `docker compose down` (without `-v`) once before starting.
- **Restart loop.** If the API container keeps restarting, for example because a migration fails, read `docker compose logs api` and stop it with `docker compose stop api`.

## HTTPS

### In development

Trust the .NET development certificate once:

```bash
dotnet dev-certs https --trust
```

On Windows and macOS this makes the certificate trusted. On Linux it depends on the distribution and the browser, and `curl` may need `-k` in tests.

Run the API with the `https` profile:

```bash
dotnet run --project src/IdentityHub.Api --launch-profile https
```

- The API answers at `https://localhost:5001`, and Swagger, available only in Development, at `https://localhost:5001/swagger`.
- `http://localhost:5000` exists only to redirect (307) to `https://localhost:5001`.
- The client app stays at `http://localhost:4200`. In development (`ng serve` / development build) it loads `config.json` with `apiUrl` pointing at `https://localhost:5001`.

### In production

- HTTPS is required. HSTS (180 days, without subdomains or preload) is sent outside `Development`; it is off in development so it does not affect other projects on `localhost`.
- Give Kestrel a certificate through environment variables, for example `Kestrel__Certificates__Default__Path=/certs/identityhub.pfx` and `Kestrel__Certificates__Default__Password=...`, or put the API behind a reverse proxy that terminates TLS. Behind a proxy, list its address in `ForwardedHeaders:KnownProxies` (see [Client IP address](#client-ip-address)).
- Never commit certificates, keys or passwords. `*.pfx` and `*.p12` are ignored by Git.

### Client IP address

Sessions, the audit log, API keys and rate limits record the client's IP address.

- IPv4 addresses received over IPv6 (`::ffff:203.0.113.7`) are saved as plain IPv4 (`203.0.113.7`), and local requests (`::1`) as `127.0.0.1`.
- Behind a reverse proxy, the API reads the client address from `X-Forwarded-For` only when the request comes from a trusted proxy. From anyone else the header is ignored, so clients cannot fake their IP.
- Rate limits count IPv4 clients by full address and IPv6 clients by their network prefix (`RateLimiting:Ipv6PrefixLength`, default `/64`), because one IPv6 host usually controls a whole `/64` and could otherwise rotate addresses to escape the limits. See [Request limits](configuration.md#request-limits).
- Trusted proxies are the addresses in `ForwardedHeaders:KnownProxies` (for example `ForwardedHeaders__KnownProxies__0=10.0.0.5`) and the networks in `ForwardedHeaders:KnownNetworks`, in CIDR notation (for example `ForwardedHeaders__KnownNetworks__0=10.0.0.0/24`). The same machine (loopback) is trusted automatically only in Development.

## Client runtime configuration

The production client build ships one artifact that can be promoted between environments without rebuilding. The API base URL is not compiled in: it comes from `config.json` at the site root, loaded at startup with `cache: 'no-store'` and `?ngsw-bypass=true` so the service worker never serves a stale copy.

Format:

```json
{ "apiUrl": "" }
```

| `apiUrl` | Meaning |
|---|---|
| `""` (empty) | Same origin. The client calls relative paths such as `/api/...`, `/connect/...` and `/.well-known/...`. Use a reverse proxy in front of the static site. |
| `https://api.example.test` | Absolute API origin. Requires CORS on the API with the exact `https` origin of the client. Trailing slashes are stripped at load time. |

Development builds copy `src/config/development/config.json` (`apiUrl` = local API). Production builds copy `src/config/production/config.json` (`apiUrl` empty) via the `assets` lists in `angular.json`. After deploy, edit only the artifact's `config.json`.

Hosting must send `Cache-Control: no-store` for `config.json` (and preferably for `index.html`).

### Same origin with reverse proxy

Example nginx fragment when the API (including the OIDC provider) is reached through the same host as the SPA:

```nginx
location /api/ { proxy_pass https://identityhub-api; }
location /connect/ { proxy_pass https://identityhub-api; }
location /.well-known/ { proxy_pass https://identityhub-api; }
```

Keep `apiUrl` empty in that environment.

### Different origin

Set `apiUrl` to the public `https` base of the API and configure `Cors:Origins` on the API with the exact client origin (no wildcards).

The CORS policy allows credentials, so the browser can send the [refresh cookie](#refresh-cookie) to `login`, `login/two-factor`, `refresh-token` and `logout`. It answers only the origins in `Cors:Origins`, never `*`. It allows the `X-IdentityHub-Client` header and lets the browser cache the preflight for 10 minutes. A proxy in front of the API must pass `Access-Control-Allow-Credentials`, `Set-Cookie` and `Cookie` through unchanged.

### Refresh cookie

The web client keeps the access token only in memory and the refresh token only in an `HttpOnly` cookie set by the API ([how it works](authentication.md#armazenamento-de-tokens-no-cliente)). Where the client is served decides whether that cookie works:

| Topology | Example | `SameSite` |
|---|---|---|
| Same origin, behind a reverse proxy (recommended) | `https://id.example.com` serves the client and proxies `/api/` | `Strict` (default) |
| Same site, different hosts | Client on `https://app.example.com`, API on `https://api.example.com` | `Strict` (default). Both must be `https` and share the registrable domain |
| Different sites | Client on `https://example-app.com`, API on `https://example-id.net` | `None`, by opt-in. Discouraged |

`SameSite=None` sends the cookie to the API from any site, so it relies on the [cross-site checks](authentication.md#cross-site-protection) alone, and browsers that block third-party cookies will drop it, which signs users out on every reload. Prefer a reverse proxy or a shared parent domain.

Settings in `Auth:RefreshCookie`:

| Key | Default | Meaning |
|---|---|---|
| `Name` | `__Secure-IdentityHub.Refresh` (`IdentityHub.Refresh` without `Secure`) | Cookie name. Outside Development, with `Secure = Always`, it must start with `__Secure-` |
| `SameSite` | `Strict` | `Strict`, `Lax` or `None` |
| `Secure` | `Always` | `Always` or `SameAsRequest`. Outside Development only `Always` is accepted |
| `AllowCrossSite` | `false` | Must be `true` to use `SameSite = None` outside Development |
| `Path` | `PathBase` + `/api/auth` | Override only when a proxy rewrites the path. Must start with `/` |

Outside Development the API does not start when these rules are broken, and with `SameSite = None` it also requires every `Cors:Origins` entry to be `https` and logs the warning `REFRESH_COOKIE_CROSS_SITE` on startup. The cookie never sets `Domain`, so it belongs to the API host only.

`appsettings.Development.json` uses `SameSite = None` with `AllowCrossSite = true`, because the development client (`http://localhost:4200`) and API (`https://localhost:5001`) differ in scheme and are therefore different sites.

The CSP `connect-src` of the client must list the API origin when `apiUrl` is absolute ([baseline](#csp-baseline)); the cookie does not change that.

## Client security headers

The client is static files. Security headers are set by the host that serves them; they are not put in `<meta>` tags (`frame-ancestors` does not work in `<meta>`, and `connect-src` depends on the deployed `apiUrl`).

### Required headers

| Header | Guidance |
|---|---|
| `Content-Security-Policy` | See policy below; replace `<API_ORIGIN>` with the API origin, or omit that token when `apiUrl` is empty (same origin). |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `no-referrer` |
| `Permissions-Policy` | Restrictive, no powerful features |
| `Strict-Transport-Security` | e.g. `max-age=15552000` on HTTPS only |
| `Cache-Control` | `no-store` for `config.json` and `index.html`; long cache only for hashed assets |

### CSP baseline

```
default-src 'self';
script-src 'self';
style-src 'self' 'unsafe-inline';
connect-src 'self' <API_ORIGIN>;
img-src 'self' data: blob: <API_ORIGIN>;
font-src 'self';
frame-ancestors 'none';
base-uri 'self';
object-src 'none';
form-action 'self'
```

`style-src 'unsafe-inline'` is required because Angular injects component styles at runtime. The production build sets `optimization.styles.inlineCritical` to `false` so the critical-CSS inliner does not add an inline event handler on `<link>`; `ngCspNonce` was not adopted because static hosting would need a dynamic nonce per response. `img-src` needs `blob:` because the client downloads avatars with the access token and shows them from memory. The E2E suite serves the production build with this policy in Chromium; still check it in a real browser on your own server before production.

### Server examples

Ready-to-adapt files for a client on `https://app.example.test` and an API on another origin, `https://api.example.test`. Replace the host names, the paths and, on nginx, the certificate. If `apiUrl` is empty, remove the API origin from the CSP and add the [proxy rules](#same-origin-with-reverse-proxy).

| Server | File | Checked by CI |
|---|---|---|
| nginx | [`examples/nginx.conf`](examples/nginx.conf) | Accepted by `nginx -t` |
| Caddy | [`examples/Caddyfile`](examples/Caddyfile) | Accepted by `caddy validate` |
| IIS | [`examples/web.config`](examples/web.config) | Only that it is valid XML. **Not tested on a real IIS server** |

CI also checks that the three send the same CSP as the [baseline](#csp-baseline). All of them follow the same rules:

- Every response carries the security headers, including `config.json` and the Angular routes, which are answered with `index.html`.
- `Cache-Control` is `no-store` for `config.json` and `index.html`, one year and `immutable` for the hashed files (`main-`, `chunk-` and `styles-`), and `no-cache` for the rest.
- `Strict-Transport-Security` is left out on purpose: browsers remember it, so add it only once HTTPS works on that host.

On nginx, keep every `add_header` in the single `location /`: a `location` with its own `add_header` drops the ones it would inherit. The nginx file goes inside the `http` block, for example in `/etc/nginx/conf.d/`. The IIS file needs the [URL Rewrite](https://www.iis.net/downloads/microsoft/url-rewrite) module.

### How to validate

1. Serve the client with the headers above.
2. Open the app in a real browser with the DevTools console open.
3. Confirm there are no CSP violations while signing in, loading avatars and navigating the SPA.
4. Do not promote a policy that has not been checked in a real browser.

## Production

Any environment other than `Development` follows these rules, besides the ones for all environments in [Configuration and secrets](configuration.md#configuration-and-secrets). The API does not start if one is broken:

| Key | Rule |
|---|---|
| `Email` | `Provider` is `Smtp`, with `Host`, `Port` and a valid `FromAddress` |
| `Email:Smtp:SecurityMode` | `StartTls` or `SslOnConnect`; `None` is refused (see [SMTP security](#smtp-security)) |
| `AllowedHosts` | Lists the accepted host names, separated by `;`. Each entry is checked: empty entries, `*`, other wildcards and local hosts are refused; a leading subdomain wildcard such as `*.example.com` is accepted |
| `Cors:Origins` | At least one origin, all `https`, without wildcards or local hosts |
| `Auth:RefreshCookie` | `Secure = Always`, a `__Secure-` name, and `SameSite = None` only with `AllowCrossSite = true` (see [Refresh cookie](#refresh-cookie)) |
| `App:ClientBaseUrl`, `Oidc:LoginUiUrl` | Absolute `https` URLs on a host that is not local |
| `RateLimiting:Enabled` | Cannot be `false` |
| `Backup:Enabled` | May be `false`, but the API logs the warning `BACKUP_DISABLED` on startup |
| `Oidc:Issuer` | `https` URL on a host that is not local |
| `SeedAdmin:RequirePasswordChange` | Cannot be `false` |
| `SessionValidation:Enabled` | Cannot be `false` |
| `Audit:IntegrityKey` | Required, with the same strength rules as `Jwt:Key` ([how to set it](configuration.md#audit-integrity-key)) |
| `Audit:Chain:SealExistingOnStartup` | Keep it `false`. `true` is only for the first start after [upgrading from a version without the chain](administration.md#upgrading-from-a-version-without-the-chain), and logs the warning `AUDIT_CHAIN_SEAL_ENABLED` |
| `DataProtection:ProtectionMode` | Must not be `None` unless `DataProtection:AllowUnprotectedKeys` is `true` (accepted risk; logs `DATA_PROTECTION_KEYS_UNPROTECTED`) |

Rules for every environment that also matter here:

| Key | Rule |
|---|---|
| `Registration:PublicEnabled` | Optional. When unset, `false` outside Development: registration answers `403` `registration_closed`. Setting it to `true` without `Registration:RequireEmailConfirmation = true` logs `REGISTRATION_ENUMERATION_OPEN` on startup ([Public registration](authentication.md#public-registration)) |
| `Auth:LoginThrottle` | Optional. `MaxFailures`, `Window` and `ResetAfter` must be positive and `LockDurations` positive and strictly increasing, or the API does not start ([Sign-in blocking](authentication.md#sign-in-blocking)) |

A local host is `localhost`, any `*.localhost` or `*.local` name, `127.0.0.0/8`, `::1`, `0.0.0.0` and `[::]`. The same definition is used for `AllowedHosts`, `Cors:Origins`, `Oidc:Issuer`, `App:ClientBaseUrl` and `Oidc:LoginUiUrl`. When several rules are broken, the API reports all of them at once, naming only the keys, never their values.

### SMTP security

`Email:Smtp:SecurityMode` sets how the API protects the connection to the SMTP server (environment variable `Email__Smtp__SecurityMode`):

| Value | Meaning | Usual port |
|---|---|---|
| `StartTls` (default) | Connects in plain text and requires the server to upgrade to TLS before anything else. Fails if the server does not offer it | `587` |
| `SslOnConnect` | TLS from the first byte | `465` |
| `None` | No encryption. Accepted only in Development, for a local test server | `25` or a local port |

- The server certificate is always validated, including revocation; there is no setting to accept any certificate.
- The username and password are sent only after the channel is encrypted. With `None` and a username set, the send fails instead of sending them in plain text.
- `StartTls` with port `465`, or `SslOnConnect` with `587` or `25`, usually means a configuration mistake. Outside Development the API starts but logs `SMTP_SECURITY_MODE_PORT_MISMATCH`.
- Values are read by name only (`StartTls`, `SslOnConnect`, `None`); numbers and other text stop the startup.

Migrating from `Email:UseSsl`: that key no longer exists and is ignored, so remove it and set `Email:Smtp:SecurityMode`. `UseSsl = true` let the client pick the mode from the port, and could fall back to plain text on a server without STARTTLS; use `SslOnConnect` on port 465 and `StartTls` otherwise. `UseSsl = false` sent everything in plain text; use `StartTls` if the server supports it, or `None` in Development only. An installation that changes nothing gets `StartTls`: if its server has no TLS, emails now fail (and `EMAIL_DELIVERY_FAILED` is logged) instead of travelling unencrypted.

### Data Protection keys

Password-reset tokens and the `IdentityHub.Idp` cookie depend on ASP.NET Data Protection. Keys are persisted under `DataProtection:KeysPath` (default `keys/dataprotection`, relative to the content root, ignored by Git).

| Key | Default | Meaning |
|---|---|---|
| `DataProtection:KeysPath` | `keys/dataprotection` | Directory for key XML files (must be writable) |
| `DataProtection:ApplicationName` | `IdentityHub` | Fixed name so instances share the same key ring |
| `DataProtection:KeyLifetimeDays` | `90` | Default key lifetime |
| `DataProtection:ProtectionMode` | `None` | `None` (Development only), `Certificate` or `Dpapi` (Windows only) |
| `DataProtection:CertificatePath` / `CertificatePassword` | empty | PFX used when mode is `Certificate` (password via secrets) |
| `DataProtection:AllowUnprotectedKeys` | `false` | Explicit risk acceptance for `None` outside Development |

Generate a self-signed certificate to protect keys at rest (it only encrypts the key ring, not TLS):

```bash
dotnet dev-certs https -ep dataprotection.pfx -p "<password>" --trust
```

Set `ProtectionMode` to `Certificate`, point `CertificatePath` at the PFX, and store `CertificatePassword` with user-secrets or an environment variable. To rotate: generate a new PFX, update the settings, restart; keep the old certificate until every key wrapped with it has expired. A future option is storing keys in the database (extra package; not in this release).

Include `keys/dataprotection` in backups together with OIDC `keys/` and secrets. **Back up the database and the Data Protection key ring at the same time, and restore them together.** Besides reset links and IdP cookies, the key ring now decrypts the authenticator (TOTP) keys and holds `login-throttle.key`: a database restored without its key ring makes every app code fail (`TotpKeyUnreadable` in the audit log; users fall back to recovery codes), and a new `login-throttle.key` only resets the sign-in blocks. On the first start of this version, plain-text authenticator keys are encrypted once and the API logs `TOTP_KEYS_PROTECTED count=N failed=M`; a database backup taken before that start still holds them in plain text. On Linux/macOS the directory is created with mode `0700` and key files with `0600` when the platform allows it.

Set these two to the public URL of the client app. Outside Development the API does not start unless each one is an absolute `https` URL on a host that is not local, so the defaults, which point to `http://localhost:4200`, are refused. In Development they are not checked. The API does not test that the address is right: with a wrong public URL it starts, and the links and redirects go to the wrong place.

- `App:ClientBaseUrl`, used in password reset links.
- `Oidc:LoginUiUrl`, where the OpenID Connect sign-in and consent screens live.

Run a **single instance** of the API: the audit log chain is ordered inside the process. See [Retention and limitations](administration.md#retention-and-limitations). [Session revocation](authentication.md#session-revocation) also depends on it to be immediate.

### HashRefreshTokens migration

Deploying a build that includes the `HashRefreshTokens` migration **ends every session**: all refresh tokens are revoked and every user's `TokenVersion` is incremented, so access tokens already in circulation stop working immediately. Users must sign in again.

Database backups taken **before** that migration still contain refresh tokens in plaintext. Those values are revoked in the migrated database, but the old backup files remain sensitive: protect or discard them according to your retention policy. See the [operations runbook](operations.md#deploy).

### RevokeRefreshTokensForCookieDelivery migration

Deploying the build that moves the refresh token into the cookie **signs everyone out**. The `RevokeRefreshTokensForCookieDelivery` migration revokes every active refresh token and increments every user's `TokenVersion`, so the tokens that the old client kept in `localStorage` stop working at once. Users sign in again and get the cookie. The old client keys are deleted by the new client on its first start. The migration changes data only; to undo it, restore the backup taken before the deploy ([rollback](operations.md#rollback)).

### Trusted proxies

Forwarded headers are used only if `ForwardedHeaders:KnownProxies` or `ForwardedHeaders:KnownNetworks` is set, and only from those addresses. Otherwise they are ignored and the API logs a warning on startup. Behind a proxy that is not listed, every request appears to come from the proxy's own IP, so all users share the same per-IP limits. A proxy on the same machine must be listed too (`127.0.0.1` or `::1`).

### Server header

The API does not send the `Server` header: Kestrel runs with `AddServerHeader = false`. Kestrel and ASP.NET Core do not send `X-Powered-By`, `X-AspNet-Version` or `X-AspNetMvc-Version` either. The E2E suite checks all four against the real API (`api-security-headers.spec.ts`).

A reverse proxy or IIS in front of the API answers the client and can add its own `Server` or `X-Powered-By`; the API cannot remove them. Remove them there:

- **nginx**: `server_tokens off;` hides only the version and keeps `Server: nginx`. Removing the header needs the `headers-more` module (`more_clear_headers Server;`).
- **Caddy**: `header -Server` in the site block.
- **IIS**: in the API's `web.config`, `<requestFiltering removeServerHeader="true" />` under `<system.webServer><security>` (IIS 10 or later) and `<remove name="X-Powered-By" />` under `<httpProtocol><customHeaders>`.

Check the answer the client gets, from outside the server: `curl -sI https://<api>/health/live` should list neither header.

### Health checks

| Endpoint | Answer |
|---|---|
| `GET /health/live` | `200` while the process responds |
| `GET /health/ready` | `200` when `Healthy` or `Degraded`, `503` when `Unhealthy` |

Both are public and return only `{"status": "..."}`. Admins get each check at `GET /api/admin/health`. [What each check covers](operations.md#probes)

- Probes go through the same host and HTTPS rules as any other request. A `Host` that is not in `AllowedHosts` gets `400`.
- Plain HTTP is redirected to HTTPS, unless a trusted proxy sends `X-Forwarded-Proto: https`.

## Releases and deployment

Each version is a `vMAJOR.MINOR.PATCH` tag on `master`. The tag triggers the [Release](../.github/workflows/release.yml) workflow, which runs the whole CI, builds the packages, checks their content, issues the provenance attestation and opens a **draft** release. A person reviews and publishes it. Deployment to the server is still manual, following the steps below.

### Cutting a version

1. Update the local `master` and confirm that CI is green on the last commit:

   ```bash
   git switch master
   git pull --ff-only
   ```

2. Create and push the tag:

   ```bash
   git tag vX.Y.Z
   git push origin vX.Y.Z
   ```

3. Wait for the **Release** workflow under **Actions**. It fails if the tag is not SemVer, if the commit is not on `master`, if CI fails or if a package has something forbidden. In those cases there is no release.
4. Under **Releases**, open the draft and review:
   - the notes, grouped by the PR labels (`breaking-change`, `security`, `feature`, `bug`, `docs`, `dependencies`; PRs with `skip-changelog` are left out);
   - the **Contract and data changes** block: changes to the OpenAPI snapshot, new migrations and keys added to or removed from `appsettings.json` since the previous tag (names only, never values);
   - the attachments: `IdentityHub-Api-X.Y.Z.zip`, `IdentityHub-Client-X.Y.Z.zip` and `SHA256SUMS`.
5. Publish the draft.

Tags with a suffix (`v1.0.0-rc.1`, `v1.1.0-beta.2`) become pre-releases. Tags with build metadata (`+...`) are refused. For the first version, a `v1.0.0-rc.1` pre-release after the third audit is recommended.

**Rehearsal without a release.** Under **Actions → Release → Run workflow**, run it on `master` with `publish` unchecked. The workflow runs CI, builds and checks the packages with the version `0.0.0-dryrun.<run number>` and keeps the zips as a run artifact for 7 days, without an attestation and without a release. `publish` checked is accepted only when the workflow runs on a tag.

### Versioning policy

| Changes | When |
|---|---|
| MAJOR | Break of the OpenAPI contract (route, field or status removed or with another meaning), removal or renaming of a configuration key, destructive migration (deletes data, revokes sessions in bulk, requires manual action) |
| MINOR | New feature, new endpoint, new configuration key with a safe default, migration that only adds |
| PATCH | Fix without a change of contract or configuration |

Before `1.0.0`, any change may break compatibility. The release notes say what changed.

### Verifying what you downloaded

Download the three attachments to the same folder and check the hashes:

```bash
sha256sum --check SHA256SUMS
```

On Windows, compare the output of `Get-FileHash -Algorithm SHA256 <file>` with the file's line in `SHA256SUMS`.

Check the provenance, that is, that the zip was built by this repository's workflow from the tag's commit:

```bash
gh attestation verify IdentityHub-Api-X.Y.Z.zip --repo <owner>/<repository>
gh attestation verify IdentityHub-Client-X.Y.Z.zip --repo <owner>/<repository>
```

The packages are not signed with a key of their own: the attestation covers the verification.

### What is in each package

- **API** (`IdentityHub-Api-X.Y.Z.zip`): output of `dotnet publish` in Release, framework-dependent and portable. There is no native executable: start it with `dotnet IdentityHub.Api.dll`. It contains the DLLs, the `.pdb` files (for readable stack traces; they contain no secrets), `appsettings.json` with every secret empty, `appsettings.Production.json` (log levels only), `web.config` for IIS, the native SQLite libraries in `runtimes/` and the `VERSION` file.
- **Client** (`IdentityHub-Client-X.Y.Z.zip`): only the servable folder of the production build (`index.html`, bundles, `config.json` with an empty `apiUrl`, service worker, icons, translations) and the `VERSION` file.

**The packages never contain** (the [`check-package.mjs`](../.github/scripts/check-package.mjs) script refuses the release if it finds them):

- `appsettings.Development.json` or any `appsettings.*.json` other than the production one;
- a value in `Jwt:Key`, `Jwt:PreviousKeys`, `Audit:IntegrityKey`, `Audit:PreviousIntegrityKeys`, `SeedAdmin:Password`, `Email:Password`, `DataProtection:CertificatePassword` or `Ai:ApiKey`;
- SQLite databases and their auxiliary files (`*.db`, `*.sqlite`, `*.sqlite3`, `*-wal`, `*-shm`, `*-journal`);
- the `keys/` (OIDC and Data Protection keys), `uploads/` (avatars), `backups/` and `logs/` folders;
- certificates and keys (`*.pfx`, `*.p12`, `*.pem`, `*.key`), `.env`, `secrets.json`, `launchSettings.json`, `*.log` and `*.bak`;
- in the client, a local address with a port (`localhost:<port>`, `127.0.0.1:<port>`) or a filled in `apiUrl`.

### Deployment steps

1. **Requirements.** The server has the ASP.NET Core 10 runtime ([Requirements](#requirements)). The data stays **outside** the package folder, with absolute paths: `ConnectionStrings:Default`, the OIDC keys (`Oidc:KeysPath` or `Oidc:SigningKeyPath` and `Oidc:EncryptionKeyPath`), `DataProtection:KeysPath`, `Storage:AvatarsPath` and `Backup:Path`. The environment's configuration comes from environment variables or the secrets vault, not from files edited inside the package.
2. **Verify** the zips ([Verifying what you downloaded](#verifying-what-you-downloaded)) and read the release's **Contract and data changes** block.
3. **Back up the database before anything else.** With `Backup:Enabled = true`, create one and write down the file name:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/admin/backups
   ```

   Without the automatic backup, stop the API (step 4) and copy the database and the `-wal` and `-shm` files, if they exist, to another folder. Save the key folders too, as described in [What to save](operations.md#what-to-save).
4. **Stop the API.** Only one instance may use the database.
5. **Preserve** the data folder, the database, the OIDC keys, the Data Protection keys, the avatars and the environment's configuration. Do not delete any of this when replacing the package.
6. **Replace the API files.** The safest way is to extract the zip into a new folder per version (for example `releases/X.Y.Z`) and point the service to it. The previous version's folder stays intact for a rollback.
7. **Publish the client.** Extract the client zip and reapply the environment's `config.json` (the one in the package has an empty `apiUrl`, see [Client runtime configuration](#client-runtime-configuration)). Keep `Cache-Control: no-store` on `config.json` and `index.html`.
8. **Check the new keys** listed in the release block and configure the ones that need a value in the environment.
9. **Start the API** with `dotnet IdentityHub.Api.dll`. Pending migrations are applied at startup, by `DatabaseInitializer`. The API does not start if a configuration rule is broken, and it lists the keys with problems.
10. **Confirm the version** in the startup log `APP_STARTED version=X.Y.Z build=<short hash> environment=Production`.
11. **Call** `GET <api>/health/ready` and expect `200`.
12. **Do a test sign-in.**

### Rolling back

> [!WARNING]
> **Migrations only move forward.** The previous version does not know the migrated database, and going back to the old binaries alone after a new migration can break the application.

1. Stop the API.
2. If the release had new migrations (see the release block), [restore the backup](operations.md#restore) taken **before** the deploy. **Everything written after that backup is lost**: accounts, sessions, audit entries, access requests.
3. Without a new migration, keep the database.
4. Go back to the previous version's folder or download its package from **Releases**: earlier releases stay available. Do the same with the client.
5. Start the API and check the version in `APP_STARTED`, `/health/ready` and a sign-in.

### Migrations that need care

Examples of why the backup before the deploy is mandatory:

- `HashRefreshTokens` revokes every refresh token and increments every user's `TokenVersion`: **everyone has to sign in again** ([details](#hashrefreshtokens-migration)). Backups taken before it still hold refresh tokens in plaintext.
- `RevokeRefreshTokensForCookieDelivery` does the same when the refresh token moves to the `HttpOnly` cookie: **this deploy signs everyone out** ([details](#revokerefreshtokensforcookiedelivery-migration)). Its `Down()` is empty; going back requires the backup.
- `AddLoginThrottles` only creates the `LoginThrottles` table and its indexes; `Down()` just removes it. On the first start of this version, the plaintext TOTP keys are encrypted with Data Protection (`TOTP_KEYS_PROTECTED`). Going back to the old binary after that leaves the previous version unable to read those keys: the app codes fail and only the recovery codes work. To go back, restore **together** the backups of the database and of the Data Protection keys taken before the deploy.
- `AddTwoFactorLastStep` only adds the `TwoFactorLastStep` column to `AspNetUsers`, null for everyone; those who already use 2FA keep signing in normally. From this version on, each app code works only once and the clock tolerance is 30 seconds on each side: check that the server clock is synchronized (NTP). The same version stops accepting access tokens without the `kid` header: any issued by an old version and still alive get `401` on the first deploy, and the client renews them through the session. A 2FA sign-in that is between the password and the code during the deploy has to start again.
- `AddOpenAccessRequestUniqueIndex` creates a unique index that accepts only one open access request (pending or approved) per person and role. Before creating it, it **closes the duplicates that already exist**: in each pair the oldest one stays; of the others, a pending one becomes `Cancelled`, an approved one in effect becomes `Revoked` and an approved one already past its end becomes `Expired`. An expired approval never takes the place of an open request. If the oldest one is pending, the newer approved access is ended and has to be approved again. Whoever loses an approved row has their `TokenVersion` incremented, and the client renews the token by itself. The migration writes no audit events. In a database without duplicates, no row changes. To see beforehand who will be affected, run this on a copy of the database: `SELECT RequesterEmail, RoleName, COUNT(*) FROM AccessRequests WHERE Status IN ('Pending', 'Approved') GROUP BY RequesterId, RoleId HAVING COUNT(*) > 1;`
- `AddAuditIntegrity` creates triggers that block changes and deletions in the audit log. The entries that already existed **are not sealed by themselves**: turn on `Audit:Chain:SealExistingOnStartup` before the first start, check for `verified: true` and turn it off ([step by step](operations.md#upgrading-a-database-from-before-the-chain)). Without this, the API starts, logs `AUDIT_CHAIN_MISSING` and verification fails. Going back to the old binary without restoring the database leaves an old version facing a schema it does not know.

Migrations that remove data (for example, cleaning up orphaned records) follow the same rule: without the earlier backup, what was removed does not come back.

### What is not automated

- **The deploy to the server.** The hosting target is not defined, and SQLite runs as a single instance, with the database on the API's disk. There is no zero-downtime switch and no replica to fail over to.
- **Publishing the release.** It starts as a draft and depends on human review.
- **Package registries.** Nothing is published to NuGet, npm or a container registry. The repository's Dockerfiles and `compose.yaml` are for [local use](#docker) only.
- **Migrations outside startup.** There is no migration script or bundle: EF Core does not generate an idempotent script for SQLite, and the API applies the migrations by itself when it starts.
