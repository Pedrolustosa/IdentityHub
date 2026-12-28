# IdentityHub

**Self-hosted identity and access management (IAM) platform**: sign-in with 2FA, fine-grained permissions, temporary access with approval, API keys, a verifiable audit trail and an OpenID Connect provider, with an interface in Portuguese and English.

[Leia em português](README.md)

[![CI](https://img.shields.io/github/actions/workflow/status/Pedrolustosa/IdentityHub/ci.yml?branch=master&style=for-the-badge&logo=githubactions&logoColor=white&label=CI)](https://github.com/Pedrolustosa/IdentityHub/actions/workflows/ci.yml) [![License: MIT](https://img.shields.io/badge/License-MIT-green?style=for-the-badge)](LICENSE)

![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=csharp&logoColor=white) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![Entity Framework Core](https://img.shields.io/badge/EF_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![SQLite](https://img.shields.io/badge/SQLite-003B57?style=for-the-badge&logo=sqlite&logoColor=white) ![OpenIddict](https://img.shields.io/badge/OpenIddict-F7931E?style=for-the-badge&logo=openid&logoColor=white) ![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white) ![Swagger](https://img.shields.io/badge/Swagger-85EA2D?style=for-the-badge&logo=swagger&logoColor=black) ![xUnit](https://img.shields.io/badge/xUnit-5E1F87?style=for-the-badge&logo=dotnet&logoColor=white) ![OpenTelemetry](https://img.shields.io/badge/OpenTelemetry-000000?style=for-the-badge&logo=opentelemetry&logoColor=white)

![Angular](https://img.shields.io/badge/Angular_22-DD0031?style=for-the-badge&logo=angular&logoColor=white) ![TypeScript](https://img.shields.io/badge/TypeScript-3178C6?style=for-the-badge&logo=typescript&logoColor=white) ![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-06B6D4?style=for-the-badge&logo=tailwindcss&logoColor=white) ![PWA](https://img.shields.io/badge/PWA-5A0FC8?style=for-the-badge&logo=pwa&logoColor=white) ![Vitest](https://img.shields.io/badge/Vitest-6E9F18?style=for-the-badge&logo=vitest&logoColor=white) ![Playwright](https://img.shields.io/badge/Playwright-2EAD33?style=for-the-badge&logo=playwright&logoColor=white) ![GitHub Actions](https://img.shields.io/badge/GitHub_Actions-2088FF?style=for-the-badge&logo=githubactions&logoColor=white)

## Screenshots

| Admin dashboard | Users |
|---|---|
| ![Admin dashboard with user, 2FA, session and access metrics](docs/imagens/painel-admin.png) | ![User list with roles, 2FA and actions](docs/imagens/usuarios.png) |

| Roles and permissions | Access simulator |
|---|---|
| ![Roles and the permission catalog](docs/imagens/perfis-permissoes.png) | ![Simulator showing effective permissions and where each comes from](docs/imagens/simulador-acesso.png) |

| Temporary access approval | Audit |
|---|---|
| ![Pending temporary access requests](docs/imagens/acesso-temporario.png) | ![Audit trail with verified integrity](docs/imagens/auditoria.png) |

<details>
<summary><strong>Sign-in screen</strong></summary>

![Sign-in screen](docs/imagens/login.png)

</details>

All screenshots use fictional data and show the interface in Portuguese.

## Highlights

- **OpenID Connect provider.** Other apps offer "Sign in with IdentityHub" without storing passwords, through the Authorization Code flow with mandatory PKCE. [Details](docs/openid-connect.md)
- **Temporary access with approval.** Instead of getting a permission "forever, just in case", a person requests a role for a few hours, someone else approves it, and the access ends by itself. [Details](docs/access-control.md#temporary-access-just-in-time)
- **Access simulator.** Answers why someone has a permission, who has a permission, and what a change would do, before making the change. [Details](docs/access-control.md#access-simulator)
- **Fine-grained permissions without privilege escalation.** Roles are built from `resource.action` permissions. A non-Admin only grants, assigns or changes what they hold permanently, and only an Admin assigns the Admin role. [Details](docs/access-control.md#roles-and-permissions)
- **Sessions that end immediately.** The access token lives only in the tab's memory. The refresh token rotates and sits in an `HttpOnly` cookie; presenting an already-rotated token again, outside a short grace window, ends the session. Changing the password, deactivating the account or resetting 2FA ends all of the user's sessions and API keys. [Details](docs/authentication.md#session-revocation)
- **Two-factor with administrative recovery.** 2FA is TOTP, with single-use recovery codes, and the authenticator key is encrypted in the database. An Admin can reset someone else's 2FA by confirming their own password, and the action is audited. [Details](docs/authentication.md#two-factor-authentication)
- **Admin-created accounts with registration closed.** Public registration is closed by default outside Development. The Admin creates the account with a temporary password, which the person changes at first sign-in. [Details](docs/administration.md#creating-accounts-with-registration-closed)
- **Tamper-evident audit.** A critical operation only completes if its event is written in the same transaction, and each event is chained to the previous one by HMAC. [Details](docs/administration.md#integrity)
- **Brute-force blocking that does not lock out the owner.** Attempts are counted per identifier and per origin (`/64` prefix for IPv6), so an attacker cannot lock the account of someone signing in from elsewhere. [Details](docs/authentication.md#sign-in-blocking)

There are also API keys with read-only or full-access scope, an optional AI assistant that only reads data and whose tools require permission, and an installable app (PWA) in Portuguese and English.

## Architecture

```mermaid
flowchart LR
    Browser["Angular client"] -->|"access token (memory)"| Api
    Browser -->|"HttpOnly cookie: renewal"| Api
    Scripts["Scripts"] -->|"API key"| Api
    Apps["Other apps"] -->|"OpenID Connect + PKCE"| Api

    subgraph Server["IdentityHubServer"]
        Api["IdentityHub.Api"] --> Application["IdentityHub.Application"]
        Api --> Infrastructure["IdentityHub.Infrastructure"]
        Infrastructure --> Application
        Application --> Domain["IdentityHub.Domain"]
    end

    Infrastructure --> Db[("SQLite")]
    Infrastructure --> Smtp["SMTP server"]
    Infrastructure -.->|optional| Ai["AI provider"]
```

- **Clean Architecture:** dependencies point inward, and `Infrastructure` implements the interfaces declared in `Application`.
- **Own CQRS:** each use case is a command or a query with its own handler (`ICommandHandler` / `IQueryHandler`), grouped by feature, with no mediator library.
- **Errors as values:** handlers return `Result` with an `ErrorKind`, and the API turns it into `ProblemDetails` with the status and a stable `code`, which the client uses to show the message in the right language ([error catalog](docs/erros.md)).
- **Client by feature:** standalone components with signals, one folder per feature in `src/app/features`, and services and guards in `src/app/core`.

## Security at a glance

- **No secrets in the repository:** the API does not start with a missing, weak or already-published value, and it names the wrong key without showing the value.
- **Credentials stored as hashes:** passwords (ASP.NET Core Identity), API keys and refresh tokens (SHA-256), and OIDC client secrets (OpenIddict).
- **Immediate revocation:** the access token is checked on every request, so changing the password, deactivating the account or resetting 2FA takes effect at once.
- **No account discovery:** sign-in answers the same for an unknown email and a wrong password, and unknown emails appear masked in the audit log.
- **Predictable errors:** every error response carries `code` and `correlationId`, and none carries an exception message.
- **Strict production:** outside Development, the API refuses wildcard CORS, local URLs, rate limiting turned off and SMTP without TLS.

These are the risks the audits left on record:
- an injected script (XSS) can still use the session while the tab is open;
- 2FA recovery codes are stored in the database without a hash, as ASP.NET Core Identity stores them;
- an attacker with many IPv6 prefixes is held back only by the per-connection request limit;
- accounts cannot be deleted or exported, only deactivated, and the audit log keeps emails, IP addresses and user agents with no retention period. A request to erase or export data means working by hand in the database: define how to anonymize an account before opening registration to the public ([Retention and limitations](docs/administration.md#retention-and-limitations)).

Details in [Authentication](docs/authentication.md) and [Access control](docs/access-control.md).

## Running it

### Docker

To try the project on your machine with only Docker: set `IDENTITYHUB_JWT_KEY`, `IDENTITYHUB_ADMIN_EMAIL` and `IDENTITYHUB_ADMIN_PASSWORD`, run `docker compose up --build` and open `http://localhost:8080`. It is for local use only, and OpenID Connect does not work over HTTP. [Variables, data and limits](docs/deployment.md#docker).

### Without Docker

**Prerequisites:** [.NET SDK 10](https://dotnet.microsoft.com/download) and [Node.js](https://nodejs.org/) 22.22.3+, 24.15+ or 26+ (the range Angular 22 accepts), with npm. The database is SQLite and is created on the first run.

### IdentityHubServer

```bash
cd IdentityHubServer
dotnet restore
dotnet user-secrets set "Jwt:Key" "<generated key>" --project src/IdentityHub.Api
dotnet user-secrets set "SeedAdmin:Email" "<your email>" --project src/IdentityHub.Api
dotnet user-secrets set "SeedAdmin:Password" "<strong password>" --project src/IdentityHub.Api
dotnet dev-certs https --trust
dotnet run --project src/IdentityHub.Api --launch-profile https
```

- **JWT key:** generate it with `openssl rand -base64 48` in Git Bash; the [PowerShell command](docs/configuration.md#generating-the-jwt-key) also works.
- **Addresses:** the API answers at `https://localhost:5001` (and `http://localhost:5000`, which redirects), and the API reference is at `https://localhost:5001/swagger`, in Development only.
- **If the API does not start:** it lists in the console every setting that is missing or unsafe.

### IdentityHubClient

```bash
cd IdentityHubClient
npm ci
npm start
```

The client opens at `http://localhost:4200` and calls the API at `https://localhost:5001` (set in `src/config/development/config.json`).

### First sign-in

On the first run, the API creates the system roles and the Admin with the `SeedAdmin:Email` and `SeedAdmin:Password` you set in user-secrets. There is no default password. The password needs 8 or more characters, with an uppercase letter, a lowercase letter and a digit. At the first sign-in the system requires a password change before anything else, and this cannot be turned off outside Development. [Details](docs/configuration.md#admin-first-access)

### Tests

```bash
# IdentityHubServer
dotnet test

# IdentityHubClient
npm test -- --watch=false
npm run lint

# E2E (IdentityHubClient): starts the Release API and the production build, with a disposable database
npx playwright install chromium
dotnet build ../IdentityHubServer/src/IdentityHub.Api -c Release
npm run build
npm run e2e
```

## Main configuration

| Key | Development | Outside Development | Effect |
|---|---|---|---|
| `Registration:PublicEnabled` | `true` when unset | `false` when unset | Opens or closes public registration. When closed, `register` answers `403 registration_closed` and accounts are created by the Admin |
| `Registration:RequireEmailConfirmation` | `false` | `false` | Requires confirming the email before the first sign-in. Recommended when registration is open |
| `Ai:Provider` | `Disabled` | `Disabled` | Turns on the assistant (`Anthropic`, with `Ai:ApiKey`). When off, the route answers `503 ai_disabled` |
| `Auth:LoginThrottle:MaxEntries` | `20000` | `20000` | Row cap of the sign-in blocking table. A row with an active block is never removed |
| `ForwardedHeaders:KnownProxies` | empty (loopback accepted) | empty: headers ignored, with a startup warning | Proxies whose `X-Forwarded-For` is accepted. Without it, all users share the proxy IP's limit |
| `Email:Provider` | `Log` | `Smtp`, required with `Host`, `Port` and `FromAddress` | Sends password reset, confirmation and 2FA-reset notices |
| `SeedAdmin:RequirePasswordChange` | `true` | `true`, and cannot be `false` | Forces the first Admin to change the password |

Every key and rule is in [Configuration](docs/configuration.md) and [Deployment](docs/deployment.md).

## Going to production

- **A single instance:** the order of the audit trail and immediate session revocation depend on process state. [Deployment](docs/deployment.md#data-protection-keys)
- **A trusted reverse proxy:** list it in `ForwardedHeaders:KnownProxies` and make it send `X-Forwarded-For`, because sign-in blocking and the limits depend on the real IP. [Trusted proxies](docs/deployment.md#trusted-proxies)
- **Back up the database together with the Data Protection key ring:** the TOTP keys are encrypted with it, and restoring one without the other makes authenticator codes fail. [What to save](docs/operacao.md#o-que-salvar)
- **Public registration:** closed by default outside Development; if you open it, turn on email confirmation. [Public registration](docs/authentication.md#public-registration)
- **At least two Admins with their own authenticators:** the last Admin who loses the authenticator only gets back in through the manual database procedure. [Admin recovery](docs/administration.md#when-an-admin-loses-the-authenticator)
- **SMTP with TLS:** required outside Development, and it carries password reset and the 2FA-reset notice. [SMTP security](docs/deployment.md#smtp-security)
- **AI assistant off (`Ai:Provider = Disabled`, the default)** until the real provider has been tested in your environment. [Assistant](docs/administration.md#ai-assistant)

The deployment, rollback, key rotation and incident runbook is in [Operations](docs/operacao.md). The release workflow, triggered by a `vX.Y.Z` tag, runs CI, builds the API and client packages with `SHA256SUMS` and a provenance attestation, and opens a draft release for review ([Releases and deployment](docs/deployment.md#releases-e-implantação)).

## Quality and engineering

Every pull request to `master` goes through CI:
- server:
  - restore locked by `packages.lock.json`;
  - `dotnet format`;
  - Release build with warnings treated as errors;
  - tests with coverage and a floor;
  - vulnerable package check;
- client:
  - ESLint and Prettier;
  - Vitest tests with coverage and a floor;
  - production build and package content check;
  - `npm audit`;
- Playwright E2E on Chromium, against the real Release API.

The security workflow runs CodeQL, dependency review and secret scanning (gitleaks). Every GitHub Action is pinned by SHA. The API contract is versioned in [`docs/openapi/identityhub.v1.json`](docs/openapi/identityhub.v1.json): a test fails if the contract changes without that file being updated.

Measured on 2026-12-22 on this version:
- server: 1496 tests, with 84.97% line and 86.10% branch coverage (floors of 82% and 80%);
- client: 708 tests, with 80.28% line and 78.63% branch coverage (floors of 78% and 76%);
- E2E: 62 scenarios.

The project went through four rounds of technical audit and a final verification, with probes against a local instance and deliberate mutations to prove the tests catch the regression. The last round closed with no critical, high, medium or low finding open, only three informational notes. That means there is no known defect of those severities, not that there is no risk (see [Security at a glance](#security-at-a-glance)). How to run each check is in [Quality](docs/qualidade.md).

## Documentation

| Guide | Contents |
|---|---|
| [Configuration](docs/configuration.md) | Settings, secrets, first Admin, request limits |
| [Deployment](docs/deployment.md) | HTTPS, production rules, reverse proxy, cookie, Data Protection, releases |
| [Operations](docs/operacao.md) | Deploy, rollback, key rotation, incidents, monitoring, backup and restore |
| [Authentication](docs/authentication.md) | Sign-in, blocking, password reset, 2FA, sessions, token storage, API keys |
| [Access control](docs/access-control.md) | Users, roles, permissions, anti-escalation rules, simulator, temporary access |
| [Administration](docs/administration.md) | Audit, account creation, 2FA reset, dashboard, AI assistant |
| [OpenID Connect](docs/openid-connect.md) | App registration, endpoints, scopes, testing with curl |
| [Client app](docs/client-app.md) | Profile photo, PWA, notifications, theme, languages |
| [Development](docs/development.md) | Tests, CI, dependencies, GitHub settings |
| [API errors](docs/erros.md) | Error format and each `code`, with status and on-screen text |
| [Quality](docs/qualidade.md) | Lint, formatting, coverage floors, OpenAPI contract, E2E |
| [OpenAPI contract](docs/openapi/identityhub.v1.json) | Versioned OpenAPI document of the API |

The operations, quality and errors guides are in Portuguese; the others are in English.

## Repository structure

```text
IdentityHub/
├── IdentityHubServer/            ASP.NET Core API (.NET 10)
│   ├── src/                      Api, Application, Domain, Infrastructure
│   └── tests/                    xUnit tests (unit, integration and contract)
├── IdentityHubClient/            Angular 22 app
│   ├── src/                      App code (core, features, layout, shared)
│   └── e2e/                      Playwright end-to-end tests
├── docs/                         Guides, OpenAPI contract and images
└── .github/                      CI, security and release workflows
```

## Author

Built by **Pedro Henrique Lustosa e Silva**: [portfolio](https://pedrolustosa.vercel.app/) and [GitHub](https://github.com/Pedrolustosa).

Distributed under the [MIT license](LICENSE).
