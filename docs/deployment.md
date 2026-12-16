# Deployment

[← Back to the README](../README.md)

HTTPS, production rules, reverse proxies and probes. For the steps of a deploy, a rollback or an incident, see the [operations runbook](operacao.md) (in Portuguese).

- [HTTPS](#https)
  - [In development](#in-development)
  - [In production](#in-production)
  - [Client IP address](#client-ip-address)
- [Production](#production)
  - [Trusted proxies](#trusted-proxies)
  - [Health checks](#health-checks)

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
- The client app stays at `http://localhost:4200` and calls the API at `https://localhost:5001` (`environment.apiUrl`).

### In production

- HTTPS is required. HSTS (180 days, without subdomains or preload) is sent outside `Development`; it is off in development so it does not affect other projects on `localhost`.
- Give Kestrel a certificate through environment variables, for example `Kestrel__Certificates__Default__Path=/certs/identityhub.pfx` and `Kestrel__Certificates__Default__Password=...`, or put the API behind a reverse proxy that terminates TLS. Behind a proxy, list its address in `ForwardedHeaders:KnownProxies` (see [Client IP address](#client-ip-address)).
- Never commit certificates, keys or passwords. `*.pfx` and `*.p12` are ignored by Git.

### Client IP address

Sessions, the audit log, API keys and rate limits record the client's IP address.

- IPv4 addresses received over IPv6 (`::ffff:203.0.113.7`) are saved as plain IPv4 (`203.0.113.7`), and local requests (`::1`) as `127.0.0.1`.
- Behind a reverse proxy, the API reads the client address from `X-Forwarded-For` only when the request comes from a trusted proxy. From anyone else the header is ignored, so clients cannot fake their IP.
- Trusted proxies are the addresses in `ForwardedHeaders:KnownProxies` (for example `ForwardedHeaders__KnownProxies__0=10.0.0.5`) and the networks in `ForwardedHeaders:KnownNetworks`, in CIDR notation (for example `ForwardedHeaders__KnownNetworks__0=10.0.0.0/24`). The same machine (loopback) is trusted automatically only in Development.

## Production

Any environment other than `Development` follows these rules, besides the ones for all environments in [Configuration and secrets](configuration.md#configuration-and-secrets). The API does not start if one is broken:

| Key | Rule |
|---|---|
| `Email` | `Provider` is `Smtp`, with `Host`, `Port` and a valid `FromAddress` |
| `AllowedHosts` | Lists the accepted host names; empty or `*` is refused |
| `Cors:Origins` | At least one origin, all `https`, without wildcards or `localhost` |
| `Backup:Enabled` | May be `false`, but the API logs the warning `BACKUP_DISABLED` on startup |
| `Oidc:Issuer` | `https` URL that is not `localhost` |
| `SeedAdmin:RequirePasswordChange` | Cannot be `false` |
| `SessionValidation:Enabled` | Cannot be `false` |
| `Audit:IntegrityKey` | Required, with the same strength rules as `Jwt:Key` ([how to set it](configuration.md#audit-integrity-key)) |

The startup check does not cover these two, whose defaults point to `localhost`. Set them to the public URL of the client app:

- `App:ClientBaseUrl`, used in password reset links.
- `Oidc:LoginUiUrl`, where the OpenID Connect sign-in and consent screens live.

Run a **single instance** of the API: the audit log chain is ordered inside the process. See [Retention and limitations](administration.md#retention-and-limitations). [Session revocation](authentication.md#session-revocation) also depends on it to be immediate.

### Trusted proxies

Forwarded headers are used only if `ForwardedHeaders:KnownProxies` or `ForwardedHeaders:KnownNetworks` is set, and only from those addresses. Otherwise they are ignored and the API logs a warning on startup. Behind a proxy that is not listed, every request appears to come from the proxy's own IP, so all users share the same per-IP limits. A proxy on the same machine must be listed too (`127.0.0.1` or `::1`).

### Health checks

| Endpoint | Answer |
|---|---|
| `GET /health/live` | `200` while the process responds |
| `GET /health/ready` | `200` when `Healthy` or `Degraded`, `503` when `Unhealthy` |

Both are public and return only `{"status": "..."}`. Admins get each check at `GET /api/admin/health`. [What each check covers](operacao.md#probes) (in Portuguese)

- Probes go through the same host and HTTPS rules as any other request. A `Host` that is not in `AllowedHosts` gets `400`.
- Plain HTTP is redirected to HTTPS, unless a trusted proxy sends `X-Forwarded-Proto: https`.
