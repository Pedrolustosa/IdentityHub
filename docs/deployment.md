# Deployment

[← Back to the README](../README.md)

HTTPS, production rules, reverse proxies, probes and how releases are cut and installed. For the steps of a deploy, a rollback or an incident, see the [operations runbook](operacao.md) (in Portuguese).

- [Requirements](#requirements)
- [Docker](#docker)
- [HTTPS](#https)
  - [In development](#in-development)
  - [In production](#in-production)
    - [Client IP address](#client-ip-address)
- [Client runtime configuration](#client-runtime-configuration)
  - [Refresh cookie](#refresh-cookie)
- [Cabeçalhos de segurança do cliente](#cabeçalhos-de-segurança-do-cliente)
- [Production](#production)
  - [Trusted proxies](#trusted-proxies)
  - [Server header](#server-header)
  - [Health checks](#health-checks)
- [Releases e implantação](#releases-e-implantação)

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

The database and the keys are backed up and restored **together** ([why](#data-protection-keys)). With the API stopped, save all three volumes to one archive outside the repository:

```bash
docker compose stop api
docker compose run --rm --no-deps -T --entrypoint tar api -C /data -cf - . > ../identityhub-data.tar
docker compose start api
```

To restore, start from empty volumes. The first command **deletes the current data**:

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

## Cabeçalhos de segurança do cliente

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
img-src 'self' data: <API_ORIGIN>;
font-src 'self';
frame-ancestors 'none';
base-uri 'self';
object-src 'none';
form-action 'self'
```

`style-src 'unsafe-inline'` is required because Angular injects component styles at runtime. The production build sets `optimization.styles.inlineCritical` to `false` so the critical-CSS inliner does not add an inline event handler on `<link>`; `ngCspNonce` was not adopted because static hosting would need a dynamic nonce per response. Validate this policy in a real browser before production; it was not browser-validated in the automation environment that applied this change.

### nginx

```nginx
server {
  listen 443 ssl;
  server_name app.example.test;
  root /var/www/identityhub-client;
  # add_header Strict-Transport-Security "max-age=15552000" always;
  add_header X-Content-Type-Options nosniff always;
  add_header Referrer-Policy no-referrer always;
  add_header Permissions-Policy "accelerometer=(),camera=(),geolocation=(),microphone=(),payment=(),usb=()" always;
  add_header Content-Security-Policy "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self' https://api.example.test; img-src 'self' data: https://api.example.test; font-src 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'; form-action 'self'" always;

  location = /config.json {
    add_header Cache-Control "no-store" always;
    try_files $uri =404;
  }

  location = /index.html {
    add_header Cache-Control "no-store" always;
    try_files $uri =404;
  }

  location / {
    try_files $uri $uri/ /index.html;
  }

  location ~* \.[0-9a-f]{8,}\.(js|css|woff2?)$ {
    expires 1y;
    add_header Cache-Control "public, immutable";
  }
}
```

### Caddy

```caddy
app.example.test {
  root * /var/www/identityhub-client
  encode gzip
  header {
    X-Content-Type-Options nosniff
    Referrer-Policy no-referrer
    Permissions-Policy "accelerometer=(),camera=(),geolocation=(),microphone=(),payment=(),usb=()"
    Content-Security-Policy "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self' https://api.example.test; img-src 'self' data: https://api.example.test; font-src 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'; form-action 'self'"
  }
  @noStore path /config.json /index.html
  header @noStore Cache-Control "no-store"
  @hashed path_regexp hashed \.[0-9a-f]{8,}\.(js|css|woff2?)$
  header @hashed Cache-Control "public, max-age=31536000, immutable"
  try_files {path} /index.html
  file_server
}
```

### IIS (`web.config`)

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <system.webServer>
    <httpProtocol>
      <customHeaders>
        <add name="X-Content-Type-Options" value="nosniff" />
        <add name="Referrer-Policy" value="no-referrer" />
        <add name="Permissions-Policy" value="accelerometer=(),camera=(),geolocation=(),microphone=(),payment=(),usb=()" />
        <add name="Content-Security-Policy" value="default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; connect-src 'self' https://api.example.test; img-src 'self' data: https://api.example.test; font-src 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'; form-action 'self'" />
      </customHeaders>
    </httpProtocol>
    <rewrite>
      <rules>
        <rule name="SpaFallback" stopProcessing="true">
          <match url=".*" />
          <conditions logicalGrouping="MatchAll">
            <add input="{REQUEST_FILENAME}" matchType="IsFile" negate="true" />
            <add input="{REQUEST_FILENAME}" matchType="IsDirectory" negate="true" />
          </conditions>
          <action type="Rewrite" url="/index.html" />
        </rule>
      </rules>
    </rewrite>
    <staticContent>
      <clientCache cacheControlMode="UseMaxAge" cacheControlMaxAge="365.00:00:00" />
    </staticContent>
    <location path="config.json">
      <system.webServer>
        <httpProtocol>
          <customHeaders>
            <add name="Cache-Control" value="no-store" />
          </customHeaders>
        </httpProtocol>
      </system.webServer>
    </location>
    <location path="index.html">
      <system.webServer>
        <httpProtocol>
          <customHeaders>
            <add name="Cache-Control" value="no-store" />
          </customHeaders>
        </httpProtocol>
      </system.webServer>
    </location>
  </system.webServer>
</configuration>
```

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

The startup check does not cover these two, whose defaults point to `localhost`. Set them to the public URL of the client app:

- `App:ClientBaseUrl`, used in password reset links.
- `Oidc:LoginUiUrl`, where the OpenID Connect sign-in and consent screens live.

Run a **single instance** of the API: the audit log chain is ordered inside the process. See [Retention and limitations](administration.md#retention-and-limitations). [Session revocation](authentication.md#session-revocation) also depends on it to be immediate.

### HashRefreshTokens migration

Deploying a build that includes the `HashRefreshTokens` migration **ends every session**: all refresh tokens are revoked and every user's `TokenVersion` is incremented, so access tokens already in circulation stop working immediately. Users must sign in again.

Database backups taken **before** that migration still contain refresh tokens in plaintext. Those values are revoked in the migrated database, but the old backup files remain sensitive: protect or discard them according to your retention policy. See the [operations runbook](operacao.md#deploy).

### RevokeRefreshTokensForCookieDelivery migration

Deploying the build that moves the refresh token into the cookie **signs everyone out**. The `RevokeRefreshTokensForCookieDelivery` migration revokes every active refresh token and increments every user's `TokenVersion`, so the tokens that the old client kept in `localStorage` stop working at once. Users sign in again and get the cookie. The old client keys are deleted by the new client on its first start. The migration changes data only; to undo it, restore the backup taken before the deploy ([rollback](operacao.md#rollback)).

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

Both are public and return only `{"status": "..."}`. Admins get each check at `GET /api/admin/health`. [What each check covers](operacao.md#probes) (in Portuguese)

- Probes go through the same host and HTTPS rules as any other request. A `Host` that is not in `AllowedHosts` gets `400`.
- Plain HTTP is redirected to HTTPS, unless a trusted proxy sends `X-Forwarded-Proto: https`.

## Releases e implantação

Cada versão é uma tag `vMAJOR.MINOR.PATCH` em `master`. A tag dispara o workflow [Release](../.github/workflows/release.yml), que roda o CI inteiro, gera os pacotes, confere o conteúdo, emite o atestado de procedência e abre um release **em rascunho**. Um humano revisa e publica. A implantação no servidor continua manual, pelo roteiro abaixo.

### Como lançar uma versão

1. Atualize a `master` local e confirme que o CI do último commit está verde:

   ```bash
   git switch master
   git pull --ff-only
   ```

2. Crie e envie a tag:

   ```bash
   git tag vX.Y.Z
   git push origin vX.Y.Z
   ```

3. Aguarde o workflow **Release** em **Actions**. Ele falha se a tag não for SemVer, se o commit não estiver na `master`, se o CI falhar ou se o pacote tiver algo proibido. Nesses casos não há release.
4. Em **Releases**, abra o rascunho e revise:
   - as notas, agrupadas pelos rótulos dos PRs (`breaking-change`, `security`, `feature`, `bug`, `docs`, `dependencies`; PRs com `skip-changelog` ficam de fora);
   - o bloco **Mudanças de contrato e de dados**: mudança no snapshot do OpenAPI, migrations novas e chaves novas ou removidas em `appsettings.json` desde a tag anterior (só os nomes, nunca valores);
   - os anexos: `IdentityHub-Api-X.Y.Z.zip`, `IdentityHub-Client-X.Y.Z.zip` e `SHA256SUMS`.
5. Publique o rascunho.

Tags com sufixo (`v1.0.0-rc.1`, `v1.1.0-beta.2`) viram pré-release. Tags com metadados de build (`+...`) são recusadas. Para a primeira versão, recomenda-se uma pré-release `v1.0.0-rc.1` depois da terceira auditoria.

**Ensaio sem release.** Em **Actions → Release → Run workflow**, rode na `master` com `publish` desmarcado. O workflow roda o CI, gera e confere os pacotes com a versão `0.0.0-dryrun.<número da execução>` e guarda os zips como artefato da execução por 7 dias, sem atestado e sem release. `publish` marcado só é aceito quando o workflow roda sobre uma tag.

### Política de versão

| Muda | Quando |
|---|---|
| MAJOR | Quebra do contrato do OpenAPI (rota, campo ou status removido ou com outro significado), remoção ou renomeação de chave de configuração, migration destrutiva (apaga dados, revoga sessões em massa, exige ação manual) |
| MINOR | Funcionalidade nova, endpoint novo, chave de configuração nova com padrão seguro, migration que só acrescenta |
| PATCH | Correção sem mudança de contrato nem de configuração |

Antes da `1.0.0`, qualquer mudança pode quebrar compatibilidade. As notas do release dizem o que mudou.

### Verificar o que baixou

Baixe os três anexos para a mesma pasta e confira os hashes:

```bash
sha256sum --check SHA256SUMS
```

No Windows, compare a saída de `Get-FileHash -Algorithm SHA256 <arquivo>` com a linha do arquivo em `SHA256SUMS`.

Confira a procedência, isto é, que o zip foi gerado pelo workflow deste repositório a partir do commit da tag:

```bash
gh attestation verify IdentityHub-Api-X.Y.Z.zip --repo <dono>/<repositório>
gh attestation verify IdentityHub-Client-X.Y.Z.zip --repo <dono>/<repositório>
```

Os pacotes não são assinados com chave própria: o atestado cobre a verificação.

### O que há em cada pacote

- **API** (`IdentityHub-Api-X.Y.Z.zip`): saída de `dotnet publish` em Release, dependente do framework e portátil. Não há executável nativo: inicie com `dotnet IdentityHub.Api.dll`. Contém as DLLs, os `.pdb` (para stack traces legíveis; não contêm segredos), `appsettings.json` com todos os segredos vazios, `appsettings.Production.json` (só níveis de log), `web.config` para IIS, as bibliotecas nativas do SQLite em `runtimes/` e o arquivo `VERSION`.
- **Cliente** (`IdentityHub-Client-X.Y.Z.zip`): só a pasta servível do build de produção (`index.html`, bundles, `config.json` com `apiUrl` vazio, service worker, ícones, traduções) e o arquivo `VERSION`.

**Os pacotes nunca contêm** (o script [`check-package.mjs`](../.github/scripts/check-package.mjs) recusa o release se encontrar):

- `appsettings.Development.json` ou qualquer `appsettings.*.json` além do de produção;
- valor em `Jwt:Key`, `Jwt:PreviousKeys`, `Audit:IntegrityKey`, `Audit:PreviousIntegrityKeys`, `SeedAdmin:Password`, `Email:Password`, `DataProtection:CertificatePassword` ou `Ai:ApiKey`;
- bancos SQLite e seus arquivos auxiliares (`*.db`, `*.sqlite`, `*.sqlite3`, `*-wal`, `*-shm`, `*-journal`);
- as pastas `keys/` (chaves OIDC e do Data Protection), `uploads/` (avatares), `backups/` e `logs/`;
- certificados e chaves (`*.pfx`, `*.p12`, `*.pem`, `*.key`), `.env`, `secrets.json`, `launchSettings.json`, `*.log` e `*.bak`;
- no cliente, endereço local com porta (`localhost:<porta>`, `127.0.0.1:<porta>`) ou `apiUrl` preenchido.

### Roteiro de implantação

1. **Requisitos.** O servidor tem o runtime do ASP.NET Core 10 ([Requirements](#requirements)). Os dados ficam **fora** da pasta do pacote, com caminhos absolutos: `ConnectionStrings:Default`, as chaves OIDC (`Oidc:KeysPath` ou `Oidc:SigningKeyPath` e `Oidc:EncryptionKeyPath`), `DataProtection:KeysPath`, `Storage:AvatarsPath` e `Backup:Path`. A configuração do ambiente vem de variáveis de ambiente ou do cofre de segredos, não de arquivos editados dentro do pacote.
2. **Verifique** os zips ([Verificar o que baixou](#verificar-o-que-baixou)) e leia o bloco **Mudanças de contrato e de dados** do release.
3. **Faça o backup do banco antes de tudo.** Com `Backup:Enabled = true`, gere um e anote o nome do arquivo:

   ```bash
   curl -X POST -H "Authorization: Bearer <token>" <api>/api/admin/backups
   ```

   Sem o backup automático, pare a API (passo 4) e copie o banco e os arquivos `-wal` e `-shm`, se existirem, para outra pasta. Salve também as pastas de chaves, conforme [O que salvar](operacao.md#o-que-salvar).
4. **Pare a API.** Só pode haver uma instância usando o banco.
5. **Preserve** a pasta de dados, o banco, as chaves OIDC, as chaves do Data Protection, os avatares e a configuração do ambiente. Não apague nada disso ao trocar o pacote.
6. **Substitua os arquivos da API.** O mais seguro é extrair o zip numa pasta nova por versão (por exemplo `releases/X.Y.Z`) e apontar o serviço para ela. A pasta da versão anterior fica intacta para a volta.
7. **Publique o cliente.** Extraia o zip do cliente e reaplique o `config.json` do ambiente (o do pacote tem `apiUrl` vazio, ver [Client runtime configuration](#client-runtime-configuration)). Mantenha `Cache-Control: no-store` em `config.json` e `index.html`.
8. **Confira as chaves novas** listadas no bloco do release e configure as que precisarem de valor no ambiente.
9. **Inicie a API** com `dotnet IdentityHub.Api.dll`. As migrations pendentes são aplicadas na subida, pelo `DatabaseInitializer`. A API não inicia se alguma regra de configuração for violada e lista as chaves com problema.
10. **Confirme a versão** no log de subida `APP_STARTED version=X.Y.Z build=<hash curto> environment=Production`.
11. **Chame** `GET <api>/health/ready` e espere `200`.
12. **Faça um login de teste.**

### Volta (rollback)

> [!WARNING]
> **As migrations só andam para frente.** A versão anterior não conhece o banco migrado, e voltar apenas os binários depois de uma migration nova pode quebrar a aplicação.

1. Pare a API.
2. Se o release tinha migrations novas (veja o bloco do release), [restaure o backup](operacao.md#restaurar) feito **antes** do deploy. **Tudo o que foi gravado depois desse backup se perde**: contas, sessões, auditoria, solicitações de acesso.
3. Sem migration nova, mantenha o banco.
4. Volte para a pasta da versão anterior ou baixe o pacote dela em **Releases**: os releases anteriores continuam disponíveis. Faça o mesmo com o cliente.
5. Inicie a API, confira a versão no `APP_STARTED`, `/health/ready` e um login.

### Migrations que exigem cuidado

Exemplos do motivo de o backup antes do deploy ser obrigatório:

- `HashRefreshTokens` revoga todos os refresh tokens e incrementa o `TokenVersion` de todos os usuários: **todos precisam entrar de novo** ([detalhes](#hashrefreshtokens-migration)). Backups feitos antes dela ainda guardam refresh tokens em texto puro.
- `RevokeRefreshTokensForCookieDelivery` faz o mesmo na troca do refresh token para o cookie `HttpOnly`: **este deploy desconecta todo mundo** ([detalhes](#revokerefreshtokensforcookiedelivery-migration)). O `Down()` é vazio; voltar exige o backup.
- `AddLoginThrottles` só cria a tabela `LoginThrottles` e seus índices; o `Down()` apenas a remove. Na primeira subida desta versão, as chaves TOTP em texto puro são cifradas com o Data Protection (`TOTP_KEYS_PROTECTED`). Voltar o binário depois disso deixa a versão anterior sem conseguir ler essas chaves: os códigos do app falham e só os códigos de recuperação funcionam. Para voltar, restaure **juntos** o backup do banco e o das chaves do Data Protection feitos antes do deploy.
- `AddTwoFactorLastStep` só acrescenta a `AspNetUsers` a coluna `TwoFactorLastStep`, nula para todos; quem já usa 2FA continua entrando normalmente. A partir desta versão, cada código do app vale uma única vez e a tolerância de relógio é de 30 segundos para cada lado: confira se o relógio do servidor está sincronizado (NTP). A mesma versão deixa de aceitar access tokens sem o cabeçalho `kid`: os que tiverem sido emitidos por uma versão antiga e ainda estiverem vivos recebem `401` no primeiro deploy, e o cliente os renova pela sessão. Um login com 2FA que estiver entre a senha e o código durante o deploy precisa recomeçar.
- `AddOpenAccessRequestUniqueIndex` cria um índice único que só aceita uma solicitação de acesso aberta (pendente ou aprovada) por pessoa e perfil. Antes de criá-lo, **encerra as duplicadas que já existirem**: em cada par fica a mais antiga; das outras, a pendente vira `Cancelled`, a aprovada em vigor vira `Revoked` e a aprovada já vencida vira `Expired`. Uma aprovada vencida nunca toma o lugar de uma aberta. Se a mais antiga for uma pendente, o acesso aprovado mais novo é encerrado e precisa ser aprovado de novo. Quem perde uma linha aprovada tem o `TokenVersion` incrementado, e o cliente renova o token sozinho. A migration não grava eventos na auditoria. Num banco sem duplicadas, nenhuma linha muda. Para ver antes quem será afetado, rode numa cópia do banco: `SELECT RequesterEmail, RoleName, COUNT(*) FROM AccessRequests WHERE Status IN ('Pending', 'Approved') GROUP BY RequesterId, RoleId HAVING COUNT(*) > 1;`
- `AddAuditIntegrity` cria gatilhos que bloqueiam alteração e exclusão na auditoria. Voltar o binário sem restaurar o banco deixa uma versão antiga diante de um esquema que ela não conhece.

Migrations que removem dados (por exemplo, limpeza de registros órfãos) seguem a mesma regra: sem o backup anterior, o que foi removido não volta.

### O que não é automatizado

- **O deploy no servidor.** O destino de hospedagem não está definido, e o SQLite roda em instância única, com o banco no disco da API. Não há janela de troca sem parada nem réplica para alternar.
- **A publicação do release.** Ele nasce em rascunho e depende de revisão humana.
- **Registros de pacote.** Nada é publicado em NuGet, npm ou registry de contêineres. Os Dockerfiles e o `compose.yaml` do repositório são só para [uso local](#docker).
- **Migrations fora da subida.** Não há script nem bundle de migration: o EF Core não gera script idempotente para SQLite, e a API aplica as migrations sozinha ao iniciar.
