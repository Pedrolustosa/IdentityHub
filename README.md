# IdentityHub

Identity and access management platform: authentication with 2FA, granular permissions, sessions, API keys, audit log, an OpenID Connect provider and an AI assistant for administrators. Available in Portuguese and English.

![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=c-sharp&logoColor=white) ![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![EF Core](https://img.shields.io/badge/EF_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![SQLite](https://img.shields.io/badge/SQLite-003B57?style=for-the-badge&logo=sqlite&logoColor=white) ![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white) ![OpenIddict](https://img.shields.io/badge/OpenIddict-F7931E?style=for-the-badge&logo=openid&logoColor=white) ![Swagger](https://img.shields.io/badge/Swagger-85EA2D?style=for-the-badge&logo=swagger&logoColor=black) ![xUnit](https://img.shields.io/badge/xUnit-5E1F87?style=for-the-badge&logo=dotnet&logoColor=white)

![Angular](https://img.shields.io/badge/Angular_22-DD0031?style=for-the-badge&logo=angular&logoColor=white) ![TypeScript](https://img.shields.io/badge/TypeScript-007ACC?style=for-the-badge&logo=typescript&logoColor=white) ![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-38B2AC?style=for-the-badge&logo=tailwind-css&logoColor=white) ![Sass](https://img.shields.io/badge/Sass-CC6699?style=for-the-badge&logo=sass&logoColor=white) ![ngx-toastr](https://img.shields.io/badge/ngx--toastr-4F46E5?style=for-the-badge&logo=angular&logoColor=white)

[![CI](https://github.com/Pedrolustosa/IdentityHub/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/Pedrolustosa/IdentityHub/actions/workflows/ci.yml) [![LinkedIn](https://img.shields.io/badge/LinkedIn-0A66C2?style=for-the-badge&logo=linkedin&logoColor=white)](https://www.linkedin.com/in/pedrolustosadev/) [![Buy Me a Coffee](https://img.shields.io/badge/Buy_Me_a_Coffee-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/pedrolustosa) [![License: MIT](https://img.shields.io/badge/License-MIT-green?style=for-the-badge)](LICENSE)

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Architecture](#architecture)
- [Getting started](#getting-started)
- [Configuration and secrets](#configuration-and-secrets)
- [Admin first access](#admin-first-access)
- [Testing](#testing)
- [Continuous integration](#continuous-integration)
- [Dependency management](#dependency-management)
- [Manual GitHub settings](#manual-github-settings)
- Features in depth
  - [Authentication and password reset](#authentication-and-password-reset)
  - [Two-factor authentication](#two-factor-authentication)
  - [Sessions](#sessions)
  - [User management](#user-management)
  - [Roles and permissions](#roles-and-permissions)
  - [API keys](#api-keys)
  - [Audit log](#audit-log)
  - [Admin dashboard](#admin-dashboard)
  - [AI assistant](#ai-assistant)
  - [Access simulator](#access-simulator)
  - [Temporary access (just-in-time)](#temporary-access-just-in-time)
  - [OpenID Connect provider](#openid-connect-provider)
  - [Profile picture](#profile-picture)
- [Request limits](#request-limits)
- [HTTPS](#https)
- [Production](#production)
- [PWA](#pwa)
- [Notifications, theme and language](#notifications-theme-and-language)
- [Security notes](#security-notes)
- [Author and support](#author-and-support)
- [License](#license)

## Features

| Area | What it does |
|---|---|
| **Authentication** | Register, login with JWT access tokens and rotating refresh tokens, password change and reset by email, lockout after failed attempts |
| **Two-factor authentication** | TOTP with any authenticator app, QR code setup, single-use recovery codes, lockout after failed codes |
| **Sessions** | List active sessions per device and IP, end one session or all the others |
| **User management** | Search and filter users, activate or deactivate accounts, assign and remove roles |
| **Roles and permissions** | System and custom roles built from granular `resource.action` permissions |
| **API keys** | Personal keys for scripts, read-only or full access, hashed at rest, rate limited |
| **Audit log** | Records every sensitive identity and access action, with filters and paging |
| **Admin dashboard** | User, login, 2FA, session and API key metrics with charts |
| **AI assistant** | Answers admin questions in natural language using read-only tools over real data |
| **Access simulator** | Explains effective permissions and simulates role changes before applying them |
| **OpenID Connect provider** | "Sign in with IdentityHub" for other apps (Authorization Code + PKCE) |
| **Profile** | Edit profile, upload a profile picture, manage connected apps |
| **Internationalization** | Full UI in Portuguese and English, switched with a flag selector |
| **Light and dark theme** | Follows the system preference until the user picks one |
| **Installable app (PWA)** | Installs on desktop and mobile, opens offline, announces new versions |

## Screenshots

| Dashboard | Dashboard in dark theme |
|---|---|
| ![Dashboard](docs/images/dashboard.png) | ![Dashboard in dark theme](docs/images/dashboard-dark.png) |

| Users | Roles and permissions |
|---|---|
| ![Users](docs/images/users.png) | ![Roles and permissions](docs/images/roles.png) |

| Access simulator: user access | Access simulator: simulate changes |
|---|---|
| ![Access simulator: user access](docs/images/access-simulator.png) | ![Access simulator: simulate changes](docs/images/access-simulator-what-if.png) |

| Audit log | Active sessions |
|---|---|
| ![Audit log](docs/images/audit.png) | ![Active sessions](docs/images/sessions.png) |

| API keys | OIDC apps |
|---|---|
| ![API keys](docs/images/api-keys.png) | ![OIDC apps](docs/images/oidc-clients.png) |

| Profile | Two-factor setup | OIDC consent |
|---|---|---|
| ![Profile](docs/images/profile.png) | ![Two-factor setup](docs/images/two-factor-setup.png) | ![OIDC consent](docs/images/oidc-consent.png) |

| Login | Login with 2FA |
|---|---|
| ![Login](docs/images/login.png) | ![Login with 2FA](docs/images/two-factor-login.png) |

All screenshots use fictional demo data.

## Architecture

The repository holds two applications:

```
IdentityHub/
├── IdentityHubServer/                 ASP.NET Core API (.NET 10)
│   ├── src/
│   │   ├── IdentityHub.Api/           Controllers, authentication, authorization, middleware
│   │   ├── IdentityHub.Application/   Use cases (command and query handlers), DTOs, abstractions
│   │   ├── IdentityHub.Domain/        Entities, enums, constants (roles, permissions)
│   │   └── IdentityHub.Infrastructure/ EF Core, ASP.NET Identity, OpenIddict, email, storage, AI client
│   └── tests/
│       └── IdentityHub.Tests/         xUnit tests
└── IdentityHubClient/                 Angular 22 SPA
    └── src/app/
        ├── core/                      Services, guards, interceptors, models, validators
        ├── features/                  One folder per feature (auth, users, roles, audit, oidc...)
        ├── layout/                    Main layout, navbar, sidebar
        └── shared/                    Reusable components (charts, dialogs, avatar...)
```

The server follows **Clean Architecture**: dependencies point inward, from `Api` to `Application` to `Domain`, and `Infrastructure` implements the interfaces declared in `Application`. Each use case is a command or query with its own handler (`ICommandHandler` / `IQueryHandler`), grouped by feature.

Main libraries: ASP.NET Core Identity, EF Core with SQLite, OpenIddict, MailKit and Swashbuckle on the server; ngx-translate and Tailwind CSS on the client.

## Getting started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22.22.3+, 24.15+ or 26+ (required by Angular 22), with npm

### Run the server

The repository ships without any password or key, so the API does not start until you provide them. From the repository root, the first time:

```
cd IdentityHubServer/src/IdentityHub.Api
dotnet user-secrets set "Jwt:Key" "<generated key>"
dotnet user-secrets set "SeedAdmin:Email" "<email>"
dotnet user-secrets set "SeedAdmin:Password" "<strong password>"
```

See [Generating the JWT key](#generating-the-jwt-key) for the first value. Then, from the repository root:

```
cd IdentityHubServer
dotnet restore
dotnet dev-certs https --trust
dotnet run --project src/IdentityHub.Api --launch-profile https
```

The API runs at `https://localhost:5001`, with Swagger at `https://localhost:5001/swagger`; `http://localhost:5000` only redirects to HTTPS (see [HTTPS](#https)). On startup it creates the SQLite database (`app.db`), the `Admin` and `User` roles and the first Admin (see [Admin first access](#admin-first-access)).

### Run the client

```
cd IdentityHubClient
npm install
npm start
```

The app runs at `http://localhost:4200`.

## Configuration and secrets

Settings live in `IdentityHubServer/src/IdentityHub.Api/appsettings.json`, with overrides in `appsettings.Development.json` and `appsettings.Production.json`. Secrets never go in those files: use [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) in development and environment variables or a secret vault elsewhere (`Section__Key`, for example `Jwt__Key`).

The API validates its configuration before accepting requests. If something is missing or unsafe, it stops and lists every problem at once, naming only the key and the broken rule, never the value.

> [!WARNING]
> Earlier versions of this repository had a JWT key and an Admin password in `appsettings.json`. They are still in the Git history and must be considered **compromised**. Generate new values (the API refuses to start with the old ones) and rotate them in every environment that ever used them. Changing the JWT key invalidates all access tokens signed with the old one.

| Key | Required in | Example |
|---|---|---|
| `Jwt:Key` | All environments. At least 32 bytes and 12 distinct characters, without placeholder text | `<generated key>` |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:AccessTokenMinutes` | All environments (defaults provided; minutes from 1 to 1440) | `IdentityHub`, `IdentityHub.Client`, `15` |
| `SeedAdmin:Email`, `SeedAdmin:Password` | All environments, only while the database has no Admin | `<email>`, `<strong password>` |
| `Oidc:Issuer` | All environments (default only suits development) | `https://id.example.com` |
| `Ai:ApiKey` | All environments, when `Ai:Provider` is not `Disabled` | `<api key>` |
| `Email:Provider`, `Email:Host`, `Email:Port`, `Email:FromAddress` | Outside Development | `Smtp`, `smtp.example.com`, `587`, `no-reply@example.com` |
| `Email:Username`, `Email:Password` | When the SMTP server requires sign-in | `<username>`, `<password>` |
| `AllowedHosts` | Outside Development | `id.example.com` |
| `Cors:Origins` | Outside Development | `https://app.example.com` |

Secrets for development, run from `IdentityHubServer/src/IdentityHub.Api`:

```
dotnet user-secrets set "Jwt:Key" "<generated key>"
dotnet user-secrets set "SeedAdmin:Email" "<email>"
dotnet user-secrets set "SeedAdmin:Password" "<strong password>"
```

### Generating the JWT key

PowerShell 7 or later:

```
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

Or with OpenSSL (included in Git Bash):

```
openssl rand -base64 48
```

Use a different key in each environment.

### Sections

| Section | Purpose | Details |
|---|---|---|
| `Jwt` | Signing key, issuer, audience and token lifetimes | [Generating the JWT key](#generating-the-jwt-key) |
| `SeedAdmin` | First Admin account | [Admin first access](#admin-first-access) |
| `Registration` | Roles a person can choose when registering (`SelfAssignableRoles`) | [Authentication](#authentication-and-password-reset) |
| `RateLimiting` | Limits per policy | [Request limits](#request-limits) |
| `App` | Client app URL used in password reset links (`ClientBaseUrl`) | [Production](#production) |
| `Email` | Password reset delivery (`Log` or `Smtp`) | [Password reset](#password-reset) |
| `TwoFactor` | Issuer name shown in authenticator apps | [Two-factor authentication](#two-factor-authentication) |
| `AccessRequests` | Temporary access limits | [Temporary access](#temporary-access-just-in-time) |
| `Ai` | AI assistant provider, model and limits | [AI assistant](#ai-assistant) |
| `Oidc` | OpenID Connect issuer, keys and token lifetimes | [OIDC configuration](#configuration) |
| `Storage` | Folder for profile pictures | [Profile picture](#profile-picture) |
| `Cors` | Origins allowed to call the API | [Production](#production) |
| `ForwardedHeaders` | Reverse proxies trusted to report the client IP | [Client IP address](#client-ip-address) |

## Admin first access

When the database has no Admin, the API creates one on startup from `SeedAdmin:Email` and `SeedAdmin:Password`. The password must have at least 8 characters, with an uppercase letter, a lowercase letter and a digit.

1. Sign in with those credentials. The client app opens the **Change password** screen.
2. Choose a new password. Until then, every other call of this account returns `403` with the code `password_change_required`; only changing the password, signing out and reading `GET /api/users/me` work.
3. All sessions end. Sign in again with the new password.

Once an Admin exists, `SeedAdmin:Email` and `SeedAdmin:Password` are no longer read and can be removed from the environment. `SeedAdmin:RequirePasswordChange` can be `false` only in Development. The creation is recorded in the audit log as `AdminBootstrapCreated`.

> [!NOTE]
> Development databases created by earlier versions keep their Admin with the old, published password. Delete `IdentityHubServer/src/IdentityHub.Api/app.db` to start over, or sign in and change that password.

## Testing

```
cd IdentityHubServer
dotnet test
```

The server has 480 xUnit tests covering handlers, startup validation, rate limits, authentication, authorization, the audit log, API keys, 2FA, the OIDC provider, the access simulator and the AI assistant tools. They use Moq and `Microsoft.AspNetCore.Mvc.Testing`.

## Continuous integration

Two GitHub Actions workflows run on every push and pull request to `master`, and can be started by hand from the **Actions** tab. Neither needs a repository secret.

| Workflow | Job | What it does |
|---|---|---|
| `ci.yml` | `backend` | Restores, builds and tests the server in Release, fails on packages with High or Critical vulnerabilities, and checks formatting (informative only) |
| `ci.yml` | `frontend` | Installs with `npm ci`, builds, and fails on High or Critical vulnerabilities in production dependencies (informative only for development ones) |
| `security.yml` | `codeql` | Static analysis of the C# and TypeScript code. Also runs every Monday |
| `security.yml` | `dependency-review` | On pull requests, refuses new dependencies with High or Critical vulnerabilities |
| `security.yml` | `secret-scan` | Looks for secrets in the pushed or proposed commits with Gitleaks |

`.gitleaks.toml` skips only the two old commits that introduced the [compromised JWT key and Admin password](#configuration-and-secrets), identified by hash.

Artifacts, kept for 7 days:

| Artifact | Content | When |
|---|---|---|
| `backend-test-results` | Test results (`.trx`) | Every run, even when tests fail |
| `identityhub-api` | Published API | Push to `master` |
| `identityhub-client` | Client build (`dist`) | Push to `master` |

To reproduce the `backend` job, run in `IdentityHubServer`:

```
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release --logger "trx;LogFileName=test-results.trx"
dotnet list package --vulnerable --include-transitive
dotnet format --verify-no-changes --no-restore
dotnet publish src/IdentityHub.Api --no-build -c Release -o publish
```

To reproduce the `frontend` job, run in `IdentityHubClient`:

```
npm ci
npm run build
npm audit --omit=dev --audit-level=high
npm audit --audit-level=high
```

The client has no tests yet. The `frontend` job runs `npm test -- --watch=false` as soon as a `*.spec.ts` file exists in `src`; whoever adds the first one must also configure a `test` target in `angular.json`. In the same way, a `lint` script in `package.json` is picked up automatically.

## Dependency management

**Server.** All NuGet versions live in `IdentityHubServer/Directory.Packages.props` (Central Package Management). The `.csproj` files list packages without a version.

- `MicrosoftPackagesVersion` sets the version of the whole Microsoft family (`Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*`, `Microsoft.Extensions.*`). Always update the family together by changing this property, never a single package.
- Transitive pinning is on, so a `PackageVersion` entry also applies to indirect dependencies. `Microsoft.Bcl.Cryptography` is there for that reason: the version that comes with the token libraries has a known vulnerability.
- Keep `System.IdentityModel.Tokens.Jwt` on the same version as the `Microsoft.IdentityModel.*` packages brought by OpenIddict.

**Client.** Versions live in `package.json` and `package-lock.json`, both versioned. Keep all `@angular/*` packages on the same minor version. The framework and the tooling (`@angular/cli`, `@angular/build`) are released separately, so their patch numbers can differ.

**Dependabot** opens weekly pull requests for NuGet, npm and GitHub Actions, with the Microsoft and Angular packages grouped. Major versions of those two groups are ignored and must be updated by hand.

## Manual GitHub settings

These cannot be set from files in the repository. Turn them on in **Settings**:

- **Branch protection for `master`**: require a pull request before merging and the status checks `backend` and `frontend`.
- **Dependency graph**, required by the `dependency-review` job, which fails while it is off.
- **Dependabot alerts** and **Dependabot security updates**, which also depend on the graph.
- **Secret scanning** with **push protection**.
- **Code scanning**: already fed by the `codeql` job. Keep CodeQL's *default setup* off, because it conflicts with the workflow.

---

## Authentication and password reset

Users register with email and password and sign in to receive a short-lived JWT access token (15 minutes by default) and a refresh token. Refresh tokens rotate on every use.

| Endpoint | Purpose |
|---|---|
| `GET /api/auth/registration-roles` | Roles that can be chosen when registering |
| `POST /api/auth/register` | Creates an account. Without `role`, the account gets `User`; a role outside the allowed list returns `403` with the code `role_not_allowed` |
| `POST /api/auth/login` | Signs in; may ask for a 2FA code (see [Two-factor authentication](#two-factor-authentication)) |
| `POST /api/auth/login/two-factor` | Second login step with an app or recovery code |
| `POST /api/auth/refresh-token` | Exchanges a refresh token for new tokens (the old one stops working) |
| `POST /api/auth/logout` | Ends the current session |
| `POST /api/auth/change-password` | Changes the password of the signed-in user (JWT only) and ends all of their sessions |
| `POST /api/auth/forgot-password` | Sends a reset link |
| `POST /api/auth/reset-password` | Sets a new password with the token from the link |

The roles allowed at registration come from `Registration:SelfAssignableRoles` (default: only `User`). `Admin` can never be in that list; it is granted only by another Admin.

After 5 wrong passwords in a row the account is locked for 15 minutes. The response is the same `401` for an unknown email, a wrong password and a locked account, so it does not reveal which one happened.

### Password reset

On the login screen, **Forgot password?** asks for the email and sends a link to the **Reset password** screen, where the user chooses a new password.

- `forgot-password` always returns the same message, whether or not the email is registered, so it cannot be used to find accounts. Attempts with an unknown email are still recorded in the audit log.
- A successful reset ends every session of the user.
- `forgot-password` and `reset-password` are limited to 5 requests per minute per IP.

In Development (`Email:Provider = Log`) the reset link is not emailed: it is written to the API console log. Outside Development the link is never logged, and the API only starts with `Email:Provider = Smtp`.

To send real emails, set `Email:Provider` to `Smtp` and fill in `Host`, `Port`, `UseSsl`, `FromAddress` and `FromName` in the `Email` section. Provide the SMTP username and password with user-secrets:

```
cd IdentityHubServer
dotnet user-secrets set "Email:Username" "<username>" --project src/IdentityHub.Api
dotnet user-secrets set "Email:Password" "<password>" --project src/IdentityHub.Api
```

or with the environment variables `Email__Username` and `Email__Password`.

## Two-factor authentication

Users can protect their account with a time-based code (TOTP) from an authenticator app such as Google Authenticator, Microsoft Authenticator or Authy.

To enable it, open **Profile → Security**, click "Enable 2FA", scan the QR code (or type the key manually) and confirm with a 6-digit code. Eight recovery codes are then shown **only once**. Copy or download them before closing. Each recovery code works a single time.

Login with 2FA has two steps:

1. `POST /api/auth/login` with email and password. If 2FA is on, the response is `{ "requiresTwoFactor": true, "challengeToken": "..." }` and no session is created. The challenge is valid for 5 minutes and cannot be used to call any other endpoint.
2. `POST /api/auth/login/two-factor` with the `challengeToken` and either `code` (6 digits) or `recoveryCode`. On success it returns the usual tokens.

Without 2FA, `login` returns `{ "requiresTwoFactor": false, "auth": { ... } }`.

Wrong codes count as failed attempts. After 5 in a row the account is temporarily locked (15 minutes, code `two_factor_locked_out`). A deactivated account stays blocked even with a valid code. `login/two-factor` and `two-factor/enable` share a limit of 5 requests per minute per IP.

Endpoints for the signed-in user (`/api/two-factor`):

| Endpoint | Purpose |
|---|---|
| `GET status` | Whether 2FA is on and how many recovery codes are left |
| `POST setup` | Creates a new key and returns it with the `otpauth://` URI (409 `two_factor_already_enabled` if it is already on) |
| `POST enable` | Confirms a code and returns the recovery codes |
| `POST disable` | Requires the current password and an app or recovery code |
| `POST recovery-codes` | Requires an app code and returns 8 new codes; the old ones stop working |

Enabling, disabling or regenerating codes ends your other sessions. Keys, URIs and recovery codes are never written to the logs or the audit log.

The name shown in the authenticator app comes from `TwoFactor:Issuer` (default `IdentityHub`).

## Sessions

Each login starts a session, so users can see where they are signed in and sign out remotely. The refresh tokens issued for a session share one session id, which stays the same across token rotation, and the access token carries it in the `sid` claim. Logging out ends the whole session.

| Endpoint | Purpose |
|---|---|
| `GET /api/sessions` | Active sessions of the signed-in user (device, IP, login time, last use), current one first |
| `DELETE /api/sessions/{sessionId}` | Ends one of your sessions (404 if it is not yours or does not exist) |
| `DELETE /api/sessions/others` | Ends every session except the current one |

Ending a session revokes its refresh tokens, but its current access token stays valid until it expires (15 minutes by default), because the API does not check the database on every request.

## User management

The **Users** page lists every account with its photo, name, email, phone, roles and status. It can be searched by name or email and filtered by role and status, page by page. Viewing it requires `users.read`; changing anything requires `users.manage`.

- **Activate / Deactivate**: a deactivated user cannot sign in, and all of their sessions end immediately. API keys of a deactivated user stop working too.
- **Manage roles**: assign or remove roles, including custom ones.

Safety rules:

| Rule | Error code |
|---|---|
| You cannot deactivate your own account | `self_deactivation` |
| You cannot remove your own `Admin` role | `self_role_removal` |
| The last active admin cannot be deactivated or lose the `Admin` role | `last_admin` |
| Only admins can assign or remove the `Admin` role | `admin_role_restricted` |

Every change, including blocked attempts, is recorded in the [audit log](#audit-log).

| Endpoint | Purpose |
|---|---|
| `GET /api/users` | Paged list. Query parameters: `search`, `role`, `isActive`, `page`, `pageSize` (1–50) |
| `PATCH /api/users/{id}/status` | Activates or deactivates a user (`{ "isActive": false }`) |
| `POST /api/users/{id}/roles` | Assigns a role (`{ "role": "..." }`) |
| `DELETE /api/users/{id}/roles/{role}` | Removes a role |

These routes are JWT only. The signed-in user's own data is under `/api/users/me` (`GET` to read, `PUT` to edit the profile or change the password).

## Roles and permissions

Access to admin areas is decided by **permissions** (`resource.action`), not by role names. A role grants a set of permissions, and a user has a permission when any of their roles grants it. API keys inherit the permissions of their owner's roles.

- The `Admin` role always has every permission, including ones added in future versions. Its permissions cannot be edited, and it cannot be renamed or deleted.
- `Admin` and `User` are system roles. `User` has no permissions by default.
- To create a custom role, open **Roles**, choose **New role**, give it a name and an optional description, then select its permissions and save. Assign it to users from **Users** > **Manage roles**.
- Custom roles cannot be deleted while they are assigned to users, and a change that would remove your own `roles.manage` is rejected.

Permission catalog:

| Permission | Grants |
|---|---|
| `users.read` | List and search users |
| `users.manage` | Activate, deactivate and change user roles |
| `roles.read` | View roles and the permission catalog |
| `roles.manage` | Create, edit and delete roles and change their permissions |
| `audit.read` | View the audit log |
| `dashboard.read` | View the admin dashboard |
| `assistant.use` | Use the AI assistant |
| `oidc.clients.read` | View the registered OpenID Connect client apps |
| `oidc.clients.manage` | Register, edit and delete OpenID Connect client apps and rotate their secrets |
| `access.simulate` | Use the access simulator |

The catalog lives in code; the database only stores which permissions each custom role has. Permissions are not stored in the JWT: the server checks them on every request, from the roles in the token, with a 5-minute cache that is invalidated immediately when a role's permissions change or a role is renamed or deleted.

Endpoints (JWT only): `GET /api/permissions`, `GET/POST /api/roles`, `PUT /api/roles/{id}`, `PUT /api/roles/{id}/permissions` and `DELETE /api/roles/{id}`. `GET /api/users/me/permissions` returns the signed-in user's effective permissions.

## API keys

Personal API keys let scripts and integrations call the API without your email and password. A key acts on behalf of its owner, with the owner's current roles.

Create one on the **API keys** page: choose a name, a scope and an expiration (30, 90 or 365 days, or none). The full key (`ihk_...`) is shown **only once**, right after it is created. Copy it then; the server stores only its SHA-256 hash and cannot show it again.

Send the key in the `X-Api-Key` header:

```
curl -H "X-Api-Key: ihk_xxxxxxxx" https://localhost:5001/api/users/me
```

- **Read-only** keys accept only `GET`, `HEAD` and `OPTIONS`. Any other method returns `403` with the code `api_key_read_only`.
- **Full access** keys can also make changes, within the owner's permissions.
- Each user can have up to **10 active keys** (`409 api_key_limit_reached`). Names must be unique among active keys (`409 api_key_name_in_use`).
- Each key is limited to **60 requests per minute** (`429`).
- A revoked or expired key, or one whose owner is deactivated, gets `401` with a generic message.

| Endpoint | Purpose |
|---|---|
| `GET /api/api-keys` | Your keys, newest first, with status `Active`, `Expired` or `Revoked` |
| `POST /api/api-keys` | Creates a key and returns it once |
| `DELETE /api/api-keys/{id}` | Revokes a key (calling it again has no effect) |

Some routes require signing in with a JWT and reject API keys: managing API keys, two-factor authentication, changing your password (`PUT /api/users/me`), administering users and roles, and the access simulator. In Swagger, use **Authorize** with either the bearer token or the `X-Api-Key` value.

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

```
cd IdentityHubServer
dotnet user-secrets set "Ai:Provider" "Anthropic" --project src/IdentityHub.Api
dotnet user-secrets set "Ai:ApiKey" "<api-key>" --project src/IdentityHub.Api
```

or the environment variables `Ai__Provider` and `Ai__ApiKey`. With a provider set and no key, the API does not start. `Ai:Model`, `Ai:MaxTokens`, `Ai:TimeoutSeconds` and `Ai:MaxToolRounds` can be changed in the `Ai` section.

## Access simulator

The **Access simulator** page (permission `access.simulate`; Admins have it implicitly) answers access questions **without changing anything**. Every route under `/api/access` is read-only and JWT-only (API keys are rejected): nothing is saved, no token is issued and no role or permission changes. To make a change for real, use the **Users** and **Roles** pages.

- **User access**: pick a user to see their roles and effective permissions, grouped by resource, with the roles each one comes from (`Implicit` for Admin). "Why this permission?" shows the decision step by step for each role and, when denied, the roles that would grant it. Deactivated users have no effective access.
- **Who has this permission**: pick a permission to list, page by page, the users that hold it and through which roles, including deactivated users (marked as such).
- **Simulate changes**: build a scenario of up to 20 changes (assign or remove a role, grant or revoke a permission on a role, delete a role, deactivate a user) and see who gains or loses access, before and after. Changes are applied in order and validated with the same rules and error codes as the real operations; a rejected change is left out and the others continue. Scenarios affecting more than 500 users are refused (`simulation_too_broad`).

Detected risks:

| Code | Severity | When |
|---|---|---|
| `last_admin_removed` | critical | No active Admin user would be left |
| `author_would_lose_roles_manage` | critical | You would lose `roles.manage` yourself |
| `user_left_without_roles` | warning | A user would be left without any role |
| `sensitive_permission_gained` | warning | A user would gain `users.manage`, `roles.manage` or `oidc.clients.manage` |
| `bulk_access_loss` | warning | More than 10 users would lose a permission |
| `change_rejected` | info | Some changes were rejected (the codes are listed) |

When the AI assistant is configured (`Ai:Provider` other than `Disabled`), an **Explain with AI** button summarizes a check or a simulation in plain text. The server recomputes the result itself and sends the model only roles, permissions, decisions, risks and anonymous labels (`user_1`, `user_2`, …), never names, emails, ids or credentials; the labels are mapped back to names locally. It is limited to 10 requests per minute per user.

| Endpoint | Purpose |
|---|---|
| `GET /api/access/users/{userId}/effective` | Effective access of a user |
| `POST /api/access/check` | Explains why a user has or lacks a permission |
| `GET /api/access/permissions/{permission}/holders?page=1&pageSize=20` | Users that hold a permission |
| `POST /api/access/simulate` | Simulates a scenario of changes |
| `POST /api/access/explain` | Plain-text explanation with AI |

## Temporary access (just-in-time)

Users do not need to carry high privileges all the time. On the **Access** page a user requests a role for a few hours with a reason (10 to 500 characters). A reviewer decides on the **Approvals** page, and the access ends by itself when the time is up.

- **Request**: only roles marked as requestable are offered, up to the role's maximum hours. A user cannot request a role they already have, cannot have two open requests or grants for the same role, and can have at most 3 pending requests. Pending requests can be cancelled by their owner and expire after 72 hours without a decision.
- **Review** (permission `access.review`; Admins have it implicitly): the Pending, Active and History tabs show the requester, the role and its permissions, the hours requested, the reason and how long it has been waiting. The reviewer can approve the same or fewer hours, deny with a note (3 to 500 characters) or revoke an active grant. The sidebar shows how many requests are pending.
- **Four eyes and no escalation**: nobody can review their own request (`self_review`), and a reviewer who is not Admin must hold every permission of the role to approve it (`insufficient_privileges`). Two reviewers deciding at the same time cannot both succeed.
- **Immediate effect**: the grant is never added to the user's roles, to the JWT or to the OIDC `role` claim. Effective permissions are the permanent roles plus the roles of active grants, checked against the server clock on every request, so access starts on approval and stops at the exact expiry or on revoke without signing in again. A background job marks finished grants and stale requests as expired, but security never depends on it. The navbar shows a countdown for each active grant, and the access simulator lists active grants as temporary sources with their expiry.
- **Requestable roles**: on the **Roles** page, edit a role and check "Can be requested temporarily" with a maximum of 1 to 72 hours. Admin is never requestable unless `AccessRequests:AllowAdminRole` is `true`; in that case only these two fields of Admin can be changed.
- **Audit**: requests, approvals, denials, cancellations, revocations and expirations are recorded with the role and the hours, never with the reason. The dashboard shows pending requests and active temporary access.

| Setting (`AccessRequests`) | Default | Meaning |
|---|---|---|
| `MaxPendingPerUser` | `3` | Pending requests a user can have at the same time |
| `PendingExpirationHours` | `72` | Hours before an undecided request expires |
| `SweepIntervalSeconds` | `60` | How often the background job tidies up statuses |
| `AllowAdminRole` | `false` | Allows Admin to be marked as requestable |

| Endpoint | Purpose |
|---|---|
| `GET /api/access-requests/requestable-roles` | Roles the user can request |
| `POST /api/access-requests` | Requests a role for some hours |
| `GET /api/access-requests/mine` | The user's own requests |
| `POST /api/access-requests/{id}/cancel` | Cancels an own pending request |
| `GET /api/access-requests?status=&search=&roleId=&page=1&pageSize=10` | Lists requests for reviewers |
| `GET /api/access-requests/pending-count` | Number of pending requests |
| `POST /api/access-requests/{id}/approve` | Approves with the granted hours and an optional note |
| `POST /api/access-requests/{id}/deny` | Denies with a note |
| `POST /api/access-requests/{id}/revoke` | Ends an active grant |

All routes are JWT-only (API keys are rejected), and the POSTs are limited to 10 requests per minute per user. `GET /api/users/me/permissions` also returns `temporaryGrants` with each active role and its expiry.

## OpenID Connect provider

IdentityHub can act as an OpenID Connect provider, so other apps can offer **Sign in with IdentityHub**. It is built on [OpenIddict](https://documentation.openiddict.com/). Tokens issued here are only for client apps: the IdentityHub API itself still accepts only its own JWT and API keys.

Only the **Authorization Code flow with PKCE (`S256`)** is supported. Implicit, password, client credentials, device and hybrid flows are disabled, `code_challenge_method=plain` is rejected, and `redirect_uri` must exactly match one of the client's registered URIs.

Endpoints:

| Endpoint | Purpose |
|---|---|
| `/.well-known/openid-configuration` | Discovery document |
| `/.well-known/jwks` | Public signing keys |
| `/connect/authorize` | Authorization (code + PKCE) |
| `/connect/token` | Exchanges a code or refresh token (30 requests per minute per IP) |
| `/connect/userinfo` | Claims of the signed-in user |
| `/connect/logout` | Ends the provider session |
| `/connect/introspect`, `/connect/revoke` | Token introspection and revocation (confidential clients) |

Scopes:

| Scope | Claims |
|---|---|
| `openid` | `sub` (always included) |
| `profile` | `name` |
| `email` | `email`, `email_verified` (always `false`: IdentityHub does not verify emails yet) |
| `roles` | `role` |
| `offline_access` | Issues a `refresh_token` |

Lifetimes: authorization code 5 minutes, access and ID tokens 15 minutes, refresh tokens 14 days. Access tokens are signed JWTs. When a refresh token is used, the user's claims are reloaded from the database, and the refresh fails with `invalid_grant` if the user was deactivated, locked out or changed their password.

### Registering a client

Users with the `oidc.clients.manage` permission register apps on the **OIDC apps** page (`oidc.clients.read` only lets them view the list). No client exists by default.

- **Public** clients (SPA, mobile) have no secret. **Confidential** clients get a secret that is shown **only once**, right after creation or rotation; the server stores only its hash.
- Redirect URIs must be absolute, without wildcards or fragments, and use HTTPS (plain HTTP only for `localhost` and `127.0.0.1`).
- **Explicit** consent shows a consent screen the first time a user signs in to the app. **Implicit** consent skips it and should be used only for first-party apps.
- Deleting a client revokes all its user authorizations and issued tokens.
- Selecting an app shows the issuer, discovery URL and `client_id` to configure in the client app.

Users see the apps they have allowed under **Profile** > **Connected apps** and can revoke access there; revoking also invalidates the app's tokens.

| Endpoint | Purpose |
|---|---|
| `GET /api/oidc/clients`, `GET /api/oidc/clients/{id}` | Registered apps (`oidc.clients.read`) |
| `POST /api/oidc/clients` | Registers an app and returns its secret once, if confidential (`oidc.clients.manage`) |
| `PUT /api/oidc/clients/{id}` | Edits an app (`oidc.clients.manage`) |
| `POST /api/oidc/clients/{id}/rotate-secret` | Issues a new secret and returns it once; the old one stops working (`oidc.clients.manage`) |
| `DELETE /api/oidc/clients/{id}` | Deletes an app and revokes its authorizations and tokens (`oidc.clients.manage`) |
| `GET /api/oidc/my-authorizations` | Apps the signed-in user has allowed |
| `DELETE /api/oidc/my-authorizations/{id}` | Revokes access for one app |

### Manual test with curl

Register a public client with `client_id` `demo`, the redirect URI `http://localhost:8080/callback` and the scopes `openid profile email offline_access`. Then generate a PKCE pair (Git Bash, Linux or macOS):

```
CODE_VERIFIER=$(openssl rand -base64 48 | tr -d '=+/\n' | cut -c1-64)
CODE_CHALLENGE=$(printf '%s' "$CODE_VERIFIER" | openssl dgst -sha256 -binary | openssl base64 | tr '+/' '-_' | tr -d '=\n')
```

Open this URL in the browser, sign in and allow access:

```
https://localhost:5001/connect/authorize?client_id=demo&response_type=code&scope=openid%20profile%20email%20offline_access&redirect_uri=http://localhost:8080/callback&code_challenge=$CODE_CHALLENGE&code_challenge_method=S256&state=xyz
```

The browser is redirected to `http://localhost:8080/callback?code=...&state=xyz`. Exchange the code within 5 minutes:

```
curl -X POST https://localhost:5001/connect/token \
  -d grant_type=authorization_code -d client_id=demo \
  -d code=THE_CODE -d redirect_uri=http://localhost:8080/callback \
  -d code_verifier=$CODE_VERIFIER

curl -H "Authorization: Bearer THE_ACCESS_TOKEN" https://localhost:5001/connect/userinfo
```

### Configuration

The `Oidc` section of `appsettings.json`:

| Key | Default | Meaning |
|---|---|---|
| `Issuer` | `https://localhost:5001` | Public URL of the API |
| `LoginUiUrl` | `http://localhost:4200` | URL of the client app, where the login and consent screens live |
| `SigningKeyPath`, `EncryptionKeyPath` | `keys/oidc-signing.pem`, `keys/oidc-encryption.pem` | RSA keys, relative to the API project |
| `AuthorizationCodeLifetimeMinutes`, `AccessTokenLifetimeMinutes`, `IdTokenLifetimeMinutes`, `RefreshTokenLifetimeDays` | `5`, `15`, `15`, `14` | Lifetimes |
| `IdpCookieSameSite` | `Lax` | `SameSite` of the provider session cookie |
| `IdpSessionHours` | `8` | How long the provider session lasts |

- If the key files do not exist, the API creates RSA 2048 keys on startup and reuses them on later runs, so issued tokens stay valid across restarts. The `keys/` folder is ignored by Git. In production, load the keys from a secret vault or certificate store and never commit them.
- After signing in, the client app opens a provider session in the `IdentityHub.Idp` cookie (HttpOnly; only the user id and sign-in time). Neither API keys nor the 2FA challenge token can open it. The cookie needs the API and the client app on the same site with `SameSite=Lax`; on different sites, use `SameSite=None`, which requires HTTPS.
- A user who still has to change their password cannot sign in to other apps: `/connect/authorize` returns `access_denied` (`interaction_required` with `prompt=none`).
- The provider requires HTTPS in every environment, and the `IdentityHub.Idp` cookie is always `Secure`.
- Signing out of IdentityHub also ends the provider session. `/connect/logout` returns to the client's registered `post_logout_redirect_uri`, or to a "signed out" page.
- Tokens, codes, secrets and keys are never logged.

## Profile picture

Users can add, change or remove their own photo on the **Profile** page. The photo appears in the top bar, on the profile page and in the users table; without one, the user's initials are shown.

- Accepted formats: PNG, JPEG and WebP. The server checks the real type from the file's bytes, ignores the name and `Content-Type` sent by the client, and rejects anything else (including SVG and GIF).
- The browser crops the image to a centered square and resizes it to 256×256 before uploading, which also removes EXIF metadata. The server accepts at most 2 MB per photo.
- Files are saved on disk with a name generated by the server, in the folder set by `Storage:AvatarsPath` (default `uploads/avatars`, relative to the API project). That folder is ignored by Git.
- Photos are served only to signed-in users, via `GET /api/users/{id}/avatar`. Only the owner can change their photo: `PUT /api/users/me/avatar` (multipart field `file`) and `DELETE /api/users/me/avatar`, limited to 10 requests per minute.

## Request limits

| Policy (`RateLimiting:<Policy>`) | Applies to | Default | Counted by |
|---|---|---|---|
| `GlobalAnonymous` | Every request without an API key | 300 per minute | IP |
| `Register` | `register` and `registration-roles` (counted separately) | 5 per 10 minutes | IP |
| `Login` | `login` | 10 per minute | IP |
| `RefreshToken` | `refresh-token` | 30 per minute | IP |
| `ChangePassword` | `change-password` | 5 per 15 minutes | User |
| `PasswordReset` | `forgot-password`, `reset-password` | 5 per minute | IP |
| `TwoFactor` | `login/two-factor`, `two-factor/enable` | 5 per minute | IP |
| `ConnectToken` | `/connect/token` | 30 per minute | IP |

Each policy has `PermitLimit` and `WindowSeconds`, for example `RateLimiting__Login__PermitLimit=20`. `RateLimiting:Enabled` turns these policies on or off. These limits are fixed in code: API keys (60 per minute per key), and the assistant, temporary access and profile picture (10 per minute per user).

Above the limit, the API answers `429` with a `Retry-After` header (seconds to wait) and this body:

```json
{
  "status": 429,
  "code": "rate_limited"
}
```

Counters are kept in memory, so each API instance counts on its own.

## HTTPS

**Development.** Trust the .NET development certificate once:

```
dotnet dev-certs https --trust
```

On Windows and macOS this makes the certificate trusted. On Linux it depends on the distribution and the browser, and `curl` may need `-k` in tests.

Run the API with the `https` profile:

```
dotnet run --project src/IdentityHub.Api --launch-profile https
```

- The API answers at `https://localhost:5001`, and Swagger at `https://localhost:5001/swagger`.
- `http://localhost:5000` exists only to redirect (307) to `https://localhost:5001`.
- The client app stays at `http://localhost:4200` and calls the API at `https://localhost:5001` (`environment.apiUrl`); CORS allows it as before.

**Production.**

- HTTPS is required. HSTS (180 days, without subdomains or preload) is sent outside `Development`; it is off in development so it does not affect other projects on `localhost`.
- Give Kestrel a certificate through environment variables, for example `Kestrel__Certificates__Default__Path=/certs/identityhub.pfx` and `Kestrel__Certificates__Default__Password=...`, or put the API behind a reverse proxy that terminates TLS. Behind a proxy, list its address in `ForwardedHeaders:KnownProxies` (see [Client IP address](#client-ip-address)).
- Never commit certificates, keys or passwords. `*.pfx` and `*.p12` are ignored by Git.

### Client IP address

Sessions, the audit log, API keys and rate limits record the client's IP address.

- IPv4 addresses received over IPv6 (`::ffff:203.0.113.7`) are saved as plain IPv4 (`203.0.113.7`), and local requests (`::1`) as `127.0.0.1`.
- Behind a reverse proxy, the API reads the client address from `X-Forwarded-For` only when the request comes from a trusted proxy. From anyone else the header is ignored, so clients cannot fake their IP.
- Trusted proxies are the addresses in `ForwardedHeaders:KnownProxies` (for example `ForwardedHeaders__KnownProxies__0=10.0.0.5`) and the networks in `ForwardedHeaders:KnownNetworks`, in CIDR notation (for example `ForwardedHeaders__KnownNetworks__0=10.0.0.0/24`). The same machine (loopback) is trusted automatically only in Development.

## Production

Any environment other than `Development` follows these rules, besides the ones for all environments in [Configuration and secrets](#configuration-and-secrets). The API does not start if one is broken:

| Key | Rule |
|---|---|
| `Email` | `Provider` is `Smtp`, with `Host`, `Port` and a valid `FromAddress` |
| `AllowedHosts` | Lists the accepted host names; empty or `*` is refused |
| `Cors:Origins` | At least one origin, all `https`, without wildcards or `localhost` |
| `Oidc:Issuer` | `https` URL that is not `localhost` |
| `SeedAdmin:RequirePasswordChange` | Cannot be `false` |

The startup check does not cover these two, whose defaults point to `localhost`. Set them to the public URL of the client app:

- `App:ClientBaseUrl`, used in password reset links.
- `Oidc:LoginUiUrl`, where the OpenID Connect sign-in and consent screens live.

**Trusted proxies.** Forwarded headers are used only if `ForwardedHeaders:KnownProxies` or `ForwardedHeaders:KnownNetworks` is set, and only from those addresses. Otherwise they are ignored and the API logs a warning on startup. Behind a proxy that is not listed, every request appears to come from the proxy's own IP, so all users share the same per-IP limits. A proxy on the same machine must be listed too (`127.0.0.1` or `::1`).

## PWA

The client app can be installed as an app on desktop and mobile. After the first visit, the interface opens without a network; a banner at the bottom says when a new version is ready ("Update now" or "Later") and when the connection drops. When the browser offers installation, an **Install app** button appears in the top bar.

- **Never cached:** API responses, tokens and any user data. The service worker caches only the app shell (HTML, JS, CSS, icons, translations), `ngsw-config.json` has no `dataGroups`, and every request to the API carries the `ngsw-bypass` header. `/api/**`, `/connect/**` and `/.well-known/**` are never answered with `index.html`.
- Without a network, screens that need the API show the usual connection error. Sign-in and token refresh need the network.
- Navigation uses the default `performance` strategy: `index.html` comes from the cache, so the app opens instantly, and a new version is announced by the banner. The app checks for updates on start and every 6 hours.
- The service worker runs only in the production build; `npm start` (`ng serve`) runs without it.

**Testing.**

```
cd IdentityHubClient
npx ng build
npx http-server -p 4200 -c-1 dist/IdentityHubClient/browser
```

Open `http://localhost:4200` in Chrome or Edge and check **DevTools → Application → Manifest / Service workers**, then install from the address bar. Installing in production requires HTTPS (`localhost` is the exception). To pick up a new build while testing, enable **Update on reload** or use **Clear site data** in the same panel.

## Notifications, theme and language

**Notifications.** Action results (saved, created, deleted, copied, failed) appear as toasts from [`ngx-toastr`](https://www.npmjs.com/package/ngx-toastr), always through `NotificationService` (`core/services/notification.service.ts`). Screens never call the Toastr directly: they pass translation keys under `toast.*` (`success`, `info`, `warning`, `error`) or an HTTP error to `fromError`, which reuses `getErrorMessage`. Field validation, load errors with a retry button, one-time secrets and the PWA banner stay on the page. Toasts never carry passwords, tokens, keys, client secrets or recovery codes.

**Theme.** The interface has a light and a dark theme, switched with the sun/moon button next to the language flags, in the top bar and on the sign-in, consent and signed-out screens.

- Until the user picks a theme, it follows the system setting (`prefers-color-scheme`) and changes along with it.
- The choice is saved in the browser (`localStorage`, key `identityhub.theme`) and wins over the system setting from then on.
- The theme is applied in `main.ts`, before Angular starts, so the page does not flash the wrong colors on load. The logic lives in `core/services/theme.service.ts`; styles use Tailwind's `dark:` variant on the `dark` class of `<html>`.

**Language.** The flags in the top bar switch between Portuguese and English. They work as a radio group: arrow keys move between flags, and Enter or Space selects one. The choice is saved in the browser.

**Adding a language.**

1. Add an entry to `LANGUAGE_OPTIONS` in `core/models/language.models.ts` (code, flag file name, native name).
2. Add `public/i18n/<code>.json` with the same keys as `en.json`.
3. Add the flag SVG to `public/flags/<flag>.svg`.
4. Add the code to the `AppLanguage` type and to the saved-language check in `core/services/language.service.ts`.

The flags come from the [flag-icons](https://github.com/lipis/flag-icons) collection (MIT license, see `public/flags/LICENSE.txt`). Only the needed SVGs are copied; the collection is not a dependency.

---

## Security notes

- Secrets (JWT key, first Admin password, SMTP credentials, AI API key, OIDC keys) are kept out of source control: use user-secrets, environment variables or a secret vault.
- Passwords are hashed by ASP.NET Core Identity. API keys and OIDC client secrets are stored only as hashes and shown once.
- Tokens, codes, secrets, keys and request bodies are never written to logs or to the audit log.
- Requests are rate limited, with stricter limits on sensitive endpoints (see [Request limits](#request-limits)).
- The API refuses to start with missing, weak or previously published secrets, and the first Admin must change their password at first sign-in.
- Serve the API over HTTPS in any non-development use (see [Production](#production)).

## Author and support

Built by **Pedro Lustosa**.

- Follow me on [LinkedIn](https://www.linkedin.com/in/pedrolustosadev/) for updates on this and other projects.
- If IdentityHub is useful to you, you can support its development on [Buy Me a Coffee](https://buymeacoffee.com/pedrolustosa).

[![LinkedIn](https://img.shields.io/badge/LinkedIn-0A66C2?style=for-the-badge&logo=linkedin&logoColor=white)](https://www.linkedin.com/in/pedrolustosadev/) [![Buy Me a Coffee](https://img.shields.io/badge/Buy_Me_a_Coffee-FFDD00?style=for-the-badge&logo=buymeacoffee&logoColor=black)](https://buymeacoffee.com/pedrolustosa)

## License

This project is licensed under the [MIT License](LICENSE).
