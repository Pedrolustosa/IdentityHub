# Development

[← Back to the README](../README.md)

Tests, continuous integration, dependencies and GitHub settings.

- [Testing](#testing)
  - [Server](#server)
  - [Frontend tests](#frontend-tests)
- [Continuous integration](#continuous-integration)
  - [Running the checks locally](#running-the-checks-locally)
- [Dependency management](#dependency-management)
- [Manual GitHub settings](#manual-github-settings)

## Testing

### Server

```bash
cd IdentityHubServer
dotnet test
```

The server has xUnit tests covering handlers, startup validation, rate limits, authentication, session revocation, authorization, the audit log, API keys, 2FA, the OIDC provider, key rotation, health checks, backups, logs, the access simulator, the AI assistant tools and the OpenAPI contract. They use Moq and `Microsoft.AspNetCore.Mvc.Testing`.

### Frontend tests

The client uses [Vitest](https://vitest.dev) with jsdom, through the Angular CLI. No browser, API or database is needed. Run in `IdentityHubClient`:

```bash
npm test                     # watches the files and runs again on every change
npm test -- --watch=false    # runs once and exits, as in CI
```

To run a single file, add `--include`, for example `npm test -- --watch=false --include=src/app/core/guards/auth.guard.spec.ts`.

**Where things live**

- Each `*.spec.ts` sits next to the file it tests.
- Shared helpers are in `src/testing`. They are left out of the production build.

| File | Content |
|---|---|
| `test-base.ts` | `useTestEnvironment()` isolates each test (clean storage, no pending requests), and `provideTestBase()` supplies the router and the fake HTTP backend |
| `test-translate.ts` | `provideTestTranslate()`, with a small dictionary. Other keys are shown as they are, so tests can look for them |
| `test-utils.ts` | Rendering a component, filling in forms, clicking, answering requests and signing in |
| `fixtures.ts`, `fake-jwt.ts`, `fake-storage.ts` | Made-up data, tokens and storage |

**Conventions**

- Test names follow the server's pattern, in English: `action_Condition_ExpectedResult`, for example `logout_WhenTheApiFails_StillClearsTheSession`.
- One behaviour per test. Look elements up by `formControlName`, `role`, `type` or translation key, never by CSS class.
- No real HTTP, no real waiting (use Vitest's fake timers) and no real passwords, keys or tokens.
- `i18n-keys.spec.ts` fails when a key used in the code is missing from `pt.json` or `en.json`, or when the two files differ.
- **Every frontend bug fix must include a test that fails without the fix.**

## Continuous integration

Two GitHub Actions workflows run on every push and pull request to `master`, and can be started by hand from the **Actions** tab. Neither needs a repository secret. A third, `release.yml`, runs on `vX.Y.Z` tags ([Releases e implantação](deployment.md#releases-e-implantação), in Portuguese).

| Workflow | Job | What it does |
|---|---|---|
| `ci.yml` | `backend` | Restores in locked mode, checks formatting, builds in Release with warnings as errors, runs the tests (including the OpenAPI snapshot) with coverage, checks the coverage floors, and fails on packages with High or Critical vulnerabilities |
| `ci.yml` | `frontend` | Installs with `npm ci`, runs ESLint and the Prettier check, runs the tests with coverage, builds, tests the pipeline and E2E support scripts with `node --test`, rejects local API addresses in the build, checks the coverage floors, and fails on High or Critical vulnerabilities in production dependencies (informative only for development ones) |
| `ci.yml` | `e2e` | After `backend` and `frontend`: builds the API in Release and the client, and runs the Playwright suite in Chromium against both ([Testes E2E](qualidade.md#testes-e2e), in Portuguese) |
| `ci.yml` | `docker` | Builds both images, starts `compose.yaml` with throwaway settings generated in the job, and checks the client, the health route, closed registration, that a forged `X-Forwarded-For` does not escape sign-in blocking, and the JSON errors of nginx. Skipped when the release runs this workflow |
| `ci.yml` | `docs` | Checks the local links and anchors of every Markdown file, that the [server examples](deployment.md#server-examples) send the documented CSP, and the examples themselves with `nginx -t`, `caddy validate` and an XML parser. Skipped when the release runs this workflow |
| `security.yml` | `codeql` | Static analysis of the C# and TypeScript code. Also runs every Monday |
| `security.yml` | `dependency-review` | On pull requests, refuses new dependencies with High or Critical vulnerabilities |
| `security.yml` | `secret-scan` | Looks for secrets in the pushed or proposed commits with Gitleaks |

`.gitleaks.toml` skips only the two old commits that introduced the [compromised JWT key and Admin password](configuration.md#configuration-and-secrets), identified by hash. `.gitleaksignore` lists the known false positives by fingerprint, each with a comment saying what it is; it is a separate file because the Gitleaks version used in CI ignores the newer `[[allowlists]]` blocks.

Artifacts, kept for 7 days:

| Artifact | Content | When |
|---|---|---|
| `backend-test-results` | Test results (`.trx`) | Every run, even when tests fail |
| `backend-coverage` | Server coverage (Cobertura XML) | Every run, even when tests fail |
| `identityhub-api` | Published API | Push to `master` |
| `identityhub-client` | Client build (`dist`) | Push to `master` |

### Running the checks locally

To reproduce the `backend` job, run in `IdentityHubServer`:

```bash
dotnet restore --locked-mode
dotnet format --verify-no-changes --no-restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build --collect "Code Coverage" --settings coverage.runsettings --results-directory ./coverage
node ../.github/scripts/check-coverage.mjs --floors ../.github/coverage-floors.json --server coverage
dotnet list package --vulnerable --include-transitive
dotnet publish src/IdentityHub.Api --no-build -c Release -o publish
```

To reproduce the `frontend` job, run in `IdentityHubClient`:

```bash
npm ci
npm run lint
npm run format:check
npm run test:coverage
npm run build
node ../.github/scripts/check-docs.mjs
node --test "../.github/scripts/*.test.mjs" "e2e/support/*.test.mjs"
node ../.github/scripts/check-package.mjs --client dist/IdentityHubClient/browser
node ../.github/scripts/check-coverage.mjs --floors ../.github/coverage-floors.json --client coverage/IdentityHubClient/coverage-summary.json
npm audit --omit=dev --audit-level=high
npm audit --audit-level=high
```

Coverage floors, the OpenAPI snapshot, lockfiles and pinned Actions are explained in [Quality](qualidade.md) (in Portuguese).

## Dependency management

**Server.** All NuGet versions live in `IdentityHubServer/Directory.Packages.props` (Central Package Management). The `.csproj` files list packages without a version.

- `MicrosoftPackagesVersion` sets the version of the whole Microsoft family (`Microsoft.AspNetCore.*`, `Microsoft.EntityFrameworkCore.*`, `Microsoft.Extensions.*`). Always update the family together by changing this property, never a single package.
- Transitive pinning is on, so a `PackageVersion` entry also applies to indirect dependencies. `Microsoft.Bcl.Cryptography` is there for that reason: the version that comes with the token libraries has a known vulnerability.
- Keep `System.IdentityModel.Tokens.Jwt` on the same version as the `Microsoft.IdentityModel.*` packages brought by OpenIddict.
- The `OpenTelemetry.*` packages (Api project only) are on 1.22.x; update them together. Since 1.21.0, `OpenTelemetry.Api` requires `System.Diagnostics.DiagnosticSource` 11.0.0, so that one package resolves outside the 10.0 family (11.0.x in `packages.lock.json`). After an update, check the lockfiles and confirm that no other package moved to 11.x.
- Restores are locked: each project has a versioned `packages.lock.json`, and CI runs `dotnet restore --locked-mode`, which fails if a lockfile is out of date. After changing a version, run `dotnet restore` and commit the updated lockfiles.
- The build treats warnings as errors (`Directory.Build.props`), except package vulnerability warnings (`NU1901`–`NU1904`), which the Dependency Review and Dependabot handle.

**Client.** Versions live in `package.json` and `package-lock.json`, both versioned. Keep all `@angular/*` packages on the same minor version. The framework and the tooling (`@angular/cli`, `@angular/build`) are released separately, so their patch numbers can differ.

**Dependabot** opens weekly pull requests for NuGet, npm, Docker base images and GitHub Actions, with the Microsoft, OpenTelemetry and Angular packages grouped. Major versions of the Microsoft and Angular groups, and of the .NET and Node images, are ignored and must be updated by hand. Actions are pinned by commit SHA with the version in a comment; Dependabot updates both.

## Manual GitHub settings

These cannot be set from files in the repository. Turn them on in **Settings**:

- **Branch protection for `master`**: require a pull request before merging and the status checks `backend`, `frontend`, `e2e`, `docker` and `docs`.
- **Dependency graph**, required by the `dependency-review` job, which fails while it is off.
- **Dependabot alerts** and **Dependabot security updates**, which also depend on the graph.
- **Secret scanning** with **push protection**.
- **Code scanning**: already fed by the `codeql` job. Keep CodeQL's *default setup* off, because it conflicts with the workflow.
