# Development

[← Back to the README](../README.md)

Tests, continuous integration, dependencies and GitHub settings.

- [Testing](#testing)
- [Continuous integration](#continuous-integration)
  - [Running the checks locally](#running-the-checks-locally)
- [Dependency management](#dependency-management)
- [Manual GitHub settings](#manual-github-settings)

## Testing

```bash
cd IdentityHubServer
dotnet test
```

The server has more than 450 xUnit tests covering handlers, startup validation, rate limits, authentication, authorization, the audit log, API keys, 2FA, the OIDC provider, the access simulator and the AI assistant tools. They use Moq and `Microsoft.AspNetCore.Mvc.Testing`.

## Continuous integration

Two GitHub Actions workflows run on every push and pull request to `master`, and can be started by hand from the **Actions** tab. Neither needs a repository secret.

| Workflow | Job | What it does |
|---|---|---|
| `ci.yml` | `backend` | Restores, builds and tests the server in Release, fails on packages with High or Critical vulnerabilities, and checks formatting (informative only) |
| `ci.yml` | `frontend` | Installs with `npm ci`, builds, and fails on High or Critical vulnerabilities in production dependencies (informative only for development ones) |
| `security.yml` | `codeql` | Static analysis of the C# and TypeScript code. Also runs every Monday |
| `security.yml` | `dependency-review` | On pull requests, refuses new dependencies with High or Critical vulnerabilities |
| `security.yml` | `secret-scan` | Looks for secrets in the pushed or proposed commits with Gitleaks |

`.gitleaks.toml` skips only the two old commits that introduced the [compromised JWT key and Admin password](configuration.md#configuration-and-secrets), identified by hash.

Artifacts, kept for 7 days:

| Artifact | Content | When |
|---|---|---|
| `backend-test-results` | Test results (`.trx`) | Every run, even when tests fail |
| `identityhub-api` | Published API | Push to `master` |
| `identityhub-client` | Client build (`dist`) | Push to `master` |

### Running the checks locally

To reproduce the `backend` job, run in `IdentityHubServer`:

```bash
dotnet restore
dotnet build --no-restore -c Release
dotnet test --no-build -c Release --logger "trx;LogFileName=test-results.trx"
dotnet list package --vulnerable --include-transitive
dotnet format --verify-no-changes --no-restore
dotnet publish src/IdentityHub.Api --no-build -c Release -o publish
```

To reproduce the `frontend` job, run in `IdentityHubClient`:

```bash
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
