# IdentityHub

**A self-hosted identity and access management platform.** Sign-in with 2FA, granular permissions, temporary access with approval, API keys, a full audit log and an OpenID Connect provider, with an admin interface in Portuguese and English.

[![CI](https://img.shields.io/github/actions/workflow/status/Pedrolustosa/IdentityHub/ci.yml?branch=master&style=for-the-badge&logo=githubactions&logoColor=white&label=CI)](https://github.com/Pedrolustosa/IdentityHub/actions/workflows/ci.yml) [![Stars](https://img.shields.io/github/stars/Pedrolustosa/IdentityHub?style=for-the-badge&logo=github&logoColor=white&label=Stars&color=F5B301)](https://github.com/Pedrolustosa/IdentityHub/stargazers) [![LinkedIn](https://img.shields.io/badge/LinkedIn-0A66C2?style=for-the-badge&logo=linkedin&logoColor=white)](https://www.linkedin.com/in/pedrolustosadev/) [![Buy Me a Coffee](https://img.shields.io/badge/Buy_Me_a_Coffee-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/pedrolustosa) [![License: MIT](https://img.shields.io/badge/License-MIT-green?style=for-the-badge)](LICENSE)

![Admin dashboard](docs/images/dashboard.png)

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Quick start](#quick-start)
- [Architecture](#architecture)
- [Security](#security)
- [Operations](#operations)
- [Quality and API contract](#quality-and-api-contract)
- [Frontend tests](#frontend-tests)
- [Documentation](#documentation)
- [Author and support](#author-and-support)
- [License](#license)

## Features

**Sign-in and account**

- **Authentication**: JWT access tokens, rotating refresh tokens, password reset by email, optional email confirmation, public registration closed by default outside Development, and sign-in blocking per identifier and connection that never locks the account itself. [Details](docs/authentication.md#authentication-and-password-reset)
- **Token storage**: the web client keeps the access token only in the tab's memory and the refresh token only in an `HttpOnly`, `SameSite=Strict` cookie, with cross-site checks on renewal and sign-out. [Details](docs/authentication.md#armazenamento-de-tokens-no-cliente)
- **Two-factor authentication**: any TOTP authenticator app, with QR code setup and single-use recovery codes; the authenticator keys are encrypted at rest. [Details](docs/authentication.md#two-factor-authentication)
- **Admin account tools**: Admins create accounts with a temporary password that must be changed at first sign-in, even with public registration closed, and reset another user's 2FA, which ends their sessions and API keys. [Details](docs/administration.md#creating-accounts-with-registration-closed)
- **Sessions**: see every signed-in device and end any session remotely, with immediate effect. [Details](docs/authentication.md#sessions)
- **API keys**: personal keys for scripts, read-only or full access, stored only as hashes. [Details](docs/authentication.md#api-keys)

**Access control**

- **Users, roles and permissions**: custom roles built from `resource.action` permissions, with rules that protect the last Admin. [Details](docs/access-control.md#roles-and-permissions)
- **Temporary access**: users request a role for a few hours, a reviewer approves it, and it ends by itself. [Details](docs/access-control.md#temporary-access-just-in-time)
- **Access simulator**: explains why someone has a permission and shows the effect of a change before you make it. [Details](docs/access-control.md#access-simulator)
- **OpenID Connect provider**: "Sign in with IdentityHub" for other apps, using Authorization Code with PKCE. [Details](docs/openid-connect.md)

**Administration**

- **Audit log**: who did what, to whom, when and from where, including failed attempts. Critical operations only complete if they are recorded, and a hash chain reveals changed records. [Details](docs/administration.md#audit-log)
- **Dashboard**: users, logins, 2FA adoption, sessions and API keys at a glance. [Details](docs/administration.md#admin-dashboard)
- **Operations**: key rotation without signing anyone out, health checks, correlated logs, verified backups and system-wide session revocation. [Runbook (in Portuguese)](docs/operacao.md)
- **AI assistant** (optional): answers admin questions in natural language through read-only tools. [Details](docs/administration.md#ai-assistant)

**Interface**

- Portuguese and English, light and dark themes, and an installable app (PWA) that opens offline. [Details](docs/client-app.md)

## Screenshots

| Access simulator | Roles and permissions |
|---|---|
| ![Access simulator showing the effect of a change](docs/images/access-simulator-what-if.png) | ![Roles and permissions](docs/images/roles.png) |

| Audit log | Dark theme |
|---|---|
| ![Audit log](docs/images/audit.png) | ![Dashboard in dark theme](docs/images/dashboard-dark.png) |

<details>
<summary><strong>More screenshots</strong></summary>

| Users | Active sessions |
|---|---|
| ![Users](docs/images/users.png) | ![Active sessions](docs/images/sessions.png) |

| Effective access of a user | API keys |
|---|---|
| ![Effective access of a user](docs/images/access-simulator.png) | ![API keys](docs/images/api-keys.png) |

| OIDC apps | OIDC consent |
|---|---|
| ![OIDC apps](docs/images/oidc-clients.png) | ![OIDC consent](docs/images/oidc-consent.png) |

| Profile | Two-factor setup |
|---|---|
| ![Profile](docs/images/profile.png) | ![Two-factor setup](docs/images/two-factor-setup.png) |

| Login | Login with 2FA |
|---|---|
| ![Login](docs/images/login.png) | ![Login with 2FA](docs/images/two-factor-login.png) |

</details>

All screenshots use fictional demo data.

## Quick start

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) and [Node.js](https://nodejs.org/) 22.22.3+, 24.15+ or 26+, with npm.

**1. Clone the repository**

```bash
git clone https://github.com/Pedrolustosa/IdentityHub.git
cd IdentityHub/IdentityHubServer
```

**2. Set the secrets**

The repository ships without any password or key, and the API does not start until you provide them. Generate a JWT key:

```bash
openssl rand -base64 48
```

On Windows, run it in Git Bash or see the [PowerShell command](docs/configuration.md#generating-the-jwt-key). Then save the key and choose the first Admin's credentials:

```bash
dotnet user-secrets set "Jwt:Key" "<generated key>" --project src/IdentityHub.Api
dotnet user-secrets set "SeedAdmin:Email" "<email>" --project src/IdentityHub.Api
dotnet user-secrets set "SeedAdmin:Password" "<strong password>" --project src/IdentityHub.Api
```

The password needs at least 8 characters, with an uppercase letter, a lowercase letter and a digit.

**3. Run the API**

```bash
dotnet dev-certs https --trust
dotnet run --project src/IdentityHub.Api --launch-profile https
```

The first run creates the SQLite database, the system roles and the Admin.

**4. Run the client**, in another terminal, from the repository root

```bash
cd IdentityHubClient
npm install
npm start
```

**5. Sign in** at `http://localhost:4200` with the Admin credentials. You are asked to [choose a new password](docs/configuration.md#admin-first-access) before anything else.

| Address | What it is |
|---|---|
| `http://localhost:4200` | Client app |
| `https://localhost:5001` | API |
| `https://localhost:5001/swagger` | API reference (Development only) |

> [!TIP]
> If the API stops on startup, read the error: it lists every missing or unsafe setting by name. See [Configuration](docs/configuration.md).

## Architecture

```mermaid
flowchart LR
    Browser["Angular client"] -->|JWT| Api
    Scripts["Scripts"] -->|API key| Api
    Apps["Other apps"] -->|OpenID Connect| Api

    subgraph Server["IdentityHubServer"]
        Api["Api"] --> Application["Application"]
        Api --> Infrastructure["Infrastructure"]
        Infrastructure --> Application
        Application --> Domain["Domain"]
    end

    Infrastructure --> Db[("SQLite")]
    Infrastructure --> Smtp["SMTP server"]
    Infrastructure -.->|optional| Ai["AI provider"]
```

The server follows **Clean Architecture**: dependencies point inward, and `Infrastructure` implements the interfaces declared in `Application`. Each use case is a command or query with its own handler (`ICommandHandler` / `IQueryHandler`), grouped by feature.

```text
IdentityHub/
├── IdentityHubServer/                   ASP.NET Core API
│   ├── src/
│   │   ├── IdentityHub.Api/             Controllers, authentication, authorization, startup checks
│   │   ├── IdentityHub.Application/     Use cases, DTOs, abstractions
│   │   ├── IdentityHub.Domain/          Entities, enums, roles and permissions
│   │   └── IdentityHub.Infrastructure/  EF Core, Identity, OpenIddict, email, storage, AI client
│   └── tests/IdentityHub.Tests/         xUnit tests
├── IdentityHubClient/                   Angular app
│   └── src/app/
│       ├── core/                        Services, guards, interceptors, models, validators
│       ├── features/                    One folder per feature
│       ├── layout/                      Main layout, navbar, sidebar
│       └── shared/                      Reusable components
└── docs/                                Documentation and images
```

### Built with

**Server**

![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=c-sharp&logoColor=white) ![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![EF Core](https://img.shields.io/badge/EF_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![SQLite](https://img.shields.io/badge/SQLite-003B57?style=for-the-badge&logo=sqlite&logoColor=white) ![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white) ![OpenIddict](https://img.shields.io/badge/OpenIddict-F7931E?style=for-the-badge&logo=openid&logoColor=white) ![Swagger](https://img.shields.io/badge/Swagger-85EA2D?style=for-the-badge&logo=swagger&logoColor=black) ![xUnit](https://img.shields.io/badge/xUnit-5E1F87?style=for-the-badge&logo=dotnet&logoColor=white)

**Client**

![Angular](https://img.shields.io/badge/Angular_22-DD0031?style=for-the-badge&logo=angular&logoColor=white) ![TypeScript](https://img.shields.io/badge/TypeScript-007ACC?style=for-the-badge&logo=typescript&logoColor=white) ![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-38B2AC?style=for-the-badge&logo=tailwind-css&logoColor=white) ![Sass](https://img.shields.io/badge/Sass-CC6699?style=for-the-badge&logo=sass&logoColor=white) ![ngx-toastr](https://img.shields.io/badge/ngx--toastr-4F46E5?style=for-the-badge&logo=angular&logoColor=white)

## Security

- **No secrets in the repository.** The API refuses to start with missing, weak or previously published values, and the first Admin must change their password at first sign-in.
- **Credentials are stored as hashes.** Passwords are hashed by ASP.NET Core Identity. API keys and refresh tokens are stored as SHA-256 hashes, and OIDC client secrets are hashed by OpenIddict; their plaintext values are shown or returned only once at issuance. The authenticator (TOTP) keys are encrypted with Data Protection, so back up and restore the database together with the key ring ([details](docs/authentication.md#authenticator-keys-at-rest)). The 2FA recovery codes are kept by ASP.NET Core Identity in the database without hashing, so protect the database file and its backups.
- **Refresh-token reuse detection.** Presenting an already-rotated refresh token outside a short grace window (`Auth:RefreshTokenReuseGraceSeconds`, default 10) ends that session, audits the event and returns `401` with `refresh_token_reused`. Within the window, concurrent tabs get a fresh rotation instead of a revoke.
- **Periodic token cleanup.** Expired and revoked refresh tokens, plus OpenIddict tokens and authorizations past retention, are removed by `Cleanup` (default every 24 hours). Audit entries are never deleted by this job.
- **Nothing sensitive in the audit log or in production logs.** Passwords, tokens, codes and keys are left out. In Development only, the password reset link is written to the console; the email confirmation link never is.
- **Tamper-evident audit log.** Critical operations and their audit entry are saved in the same transaction, and each entry is linked to the previous one by an HMAC. [See how it works](docs/administration.md#integrity)
- **Immediate session revocation.** Access tokens are checked on every request. Changing or resetting the password and deactivating a user revoke every refresh token, provider session and API key of that user, and the emergency revoke-all does the same for every user. Changing their roles makes their access tokens outdated, so the next renewal carries the new roles. Ending a session revokes only that session. [See what each action covers](docs/authentication.md#session-revocation)
- **No account discovery at sign-in.** Unknown emails and wrong passwords get the same answer in the same time, and a blocked identifier gets the same `429` whether it exists or not. Outside Development public registration is closed by default (`Registration:PublicEnabled`); when it is opened, email confirmation (`Registration:RequireEmailConfirmation`) closes the same gap at registration. [See the details](docs/authentication.md#account-enumeration)
- **Emails off the request path.** Reset and confirmation emails go through an in-memory queue with retries, and SMTP always uses TLS outside Development (`Email:Smtp:SecurityMode`, default `StartTls`; `UseSsl` was removed). [SMTP security](docs/deployment.md#smtp-security)
- **Request limits** on every route, stricter on sign-in and other sensitive ones. IPv6 clients are counted by `/64` prefix (`RateLimiting:Ipv6PrefixLength`). [See the limits](docs/configuration.md#request-limits)
- **Strict production checks.** Outside Development the API refuses to start with rate limiting off, non-https or local public URLs, or wildcard and local `AllowedHosts`. [See the rules](docs/deployment.md#production)
- **Automated checks** on every pull request: build with warnings as errors, formatting, lint, tests with coverage floors, the OpenAPI contract, CodeQL, vulnerable dependencies and secret scanning. [See the pipelines](docs/development.md#continuous-integration)

> [!WARNING]
> Early versions of this repository had a JWT key and an Admin password in `appsettings.json`. They remain in the Git history and are **compromised**. If you ever used them, [replace them](docs/configuration.md#configuration-and-secrets).

Before going to production, read [Deployment](docs/deployment.md).

## Operations

- **Health checks**: `/health/live` and `/health/ready` for probes, with details for Admins at `/api/admin/health`.
- **Key rotation**: JWT and audit keys accept previous keys during a rotation. OIDC keys are rotated from the admin interface, without a restart.
- **Logs**: JSON outside Development, with a correlation id that users see as a support code when the server fails.
- **Backups**: online SQLite backups on a schedule, checked before they are kept. Off by default.
- **Token cleanup**: `Cleanup` removes expired/revoked refresh tokens and prunes OpenIddict tokens/authorizations on a schedule; retention defaults are 30 days (refresh) and 14 days (OIDC). Audit is never cleaned by this job.

The [operations runbook](docs/operacao.md) (in Portuguese) has the steps for deploy, rollback, rotation, incidents, monitoring and restore.

Versions are cut from `vX.Y.Z` tags: the release workflow runs CI, builds and checks the API and client packages, adds `SHA256SUMS` and a provenance attestation, and opens a draft release for review. [Releases e implantação](docs/deployment.md#releases-e-implantação) (in Portuguese) has the release steps, the version policy, the deploy checklist and the rollback.

Metrics and traces can be pushed to an OpenTelemetry collector over OTLP. Telemetry is off by default; [Observabilidade](docs/operacao.md#observabilidade) (in Portuguese) lists the settings, metrics, spans and suggested alerts.

## Quality and API contract

- Every pull request must pass the server build with warnings as errors, `dotnet format`, ESLint and Prettier on the client, and both test suites.
- Line and branch coverage of the server and the client cannot drop below the floors in [`.github/coverage-floors.json`](.github/coverage-floors.json). Floors only go up.
- The OpenAPI document is versioned in [`docs/openapi/identityhub.v1.json`](docs/openapi/identityhub.v1.json). A test fails when the API contract changes without updating it, so every contract change shows up in the pull request diff.
- NuGet restores are locked by `packages.lock.json`, and every GitHub Action is pinned by commit SHA.
- A Playwright end-to-end suite runs the production client build against the real API in Chromium on every pull request: `npm run e2e` in `IdentityHubClient`.
- How to run each check, regenerate the snapshot and update locks: [Quality](docs/qualidade.md) (in Portuguese).

## Frontend tests

The client has Vitest unit and component tests. They need no browser and no running API. In `IdentityHubClient`:

```bash
npm ci                       # first time only
npm test                     # runs again on every change
npm test -- --watch=false    # runs once
npm run test:coverage        # runs once with coverage, as in CI
```

Each `*.spec.ts` sits next to the file it tests, shared helpers live in `src/testing`, and names follow `action_Condition_ExpectedResult`. Every frontend bug fix must include a test. [See the conventions](docs/development.md#frontend-tests)

## Documentation

| Guide | What it covers |
|---|---|
| [Configuration](docs/configuration.md) | Settings, secrets, first Admin, request limits |
| [Deployment](docs/deployment.md) | HTTPS, production rules, reverse proxies, releases and deploy checklist |
| [Operations](docs/operacao.md) (in Portuguese) | Deploy, rollback, key rotation, incidents, monitoring, backup and restore |
| [Authentication](docs/authentication.md) | Sign-in, password reset, 2FA, sessions, API keys |
| [Access control](docs/access-control.md) | Users, roles, permissions, access simulator, temporary access |
| [Administration](docs/administration.md) | Audit log, dashboard, AI assistant |
| [OpenID Connect](docs/openid-connect.md) | Registering apps, endpoints, scopes, test with curl |
| [Client app](docs/client-app.md) | Profile picture, PWA, notifications, theme, languages |
| [Development](docs/development.md) | Tests, CI, dependencies, GitHub settings |
| [API errors](docs/erros.md) (in Portuguese) | Error format, every `code` with its status and screen text, stability rules |
| [Quality](docs/qualidade.md) (in Portuguese) | Lint, formatting, coverage floors, OpenAPI snapshot, locked restore, pinned Actions |

## Author and support

Built by **Pedro Lustosa**. If IdentityHub is useful to you, you can support it in these ways:

- ⭐ **[Star the repository](https://github.com/Pedrolustosa/IdentityHub)**: it is free and helps other people find the project.
- Follow me on [LinkedIn](https://www.linkedin.com/in/pedrolustosadev/) for updates on this and other projects.
- Support the development on [Buy Me a Coffee](https://buymeacoffee.com/pedrolustosa).

## License

Licensed under the [MIT License](LICENSE).
