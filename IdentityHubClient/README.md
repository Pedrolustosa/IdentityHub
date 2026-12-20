# IdentityHub client

[← Back to the README](../README.md)

Angular 22 single-page app for IdentityHub: sign-in, profile, sessions, two-factor authentication, API keys, temporary access and the admin screens. It talks only to the IdentityHub API; see the [main README](../README.md) for the whole project and [docs/](../docs) for the guides.

## Requirements

- [Node.js](https://nodejs.org/) 22.22.3+, 24.15+ or 26+ (the range Angular 22 supports), with npm.
- The IdentityHub API running locally for `npm start` (see the [Quick start](../README.md#quick-start)). Tests and builds do not need it.

## Commands

Run them in `IdentityHubClient`:

| Command                     | What it does                                                          |
| --------------------------- | --------------------------------------------------------------------- |
| `npm ci`                    | Installs the exact versions from `package-lock.json`                  |
| `npm start`                 | Serves the app at `http://localhost:4200` and reloads on every change |
| `npm test`                  | Runs the Vitest unit and component tests, again on every change       |
| `npm test -- --watch=false` | Runs the tests once                                                   |
| `npm run test:coverage`     | Runs the tests once and writes the coverage report to `coverage/`     |
| `npm run lint`              | ESLint with the angular-eslint rules; fails on any error or warning   |
| `npm run format:check`      | Checks Prettier formatting; `npm run format` fixes it                 |
| `npm run build`             | Production build in `dist/`                                           |

CI runs `npm ci`, `lint`, `format:check`, `test:coverage` and `build`, then checks the coverage floors. See [Quality](../docs/qualidade.md) (in Portuguese).

## Runtime configuration

The API address is not compiled into the build. The app reads `config.json` from the site root at startup:

```json
{ "apiUrl": "" }
```

- Development builds use `src/config/development/config.json`, which points at the local API.
- Production builds use `src/config/production/config.json`, with an empty `apiUrl`: the app calls the API on the same origin, through a reverse proxy.
- To deploy, edit only the `config.json` of the built artifact. The same build can be promoted between environments.

Details, including CORS and caching rules: [Client runtime configuration](../docs/deployment.md#client-runtime-configuration).

## More

- [Client app](../docs/client-app.md): profile picture, PWA, notifications, theme and languages.
- [Development](../docs/development.md#frontend-tests): test helpers and conventions.
