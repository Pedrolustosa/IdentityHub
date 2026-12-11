# IdentityHub

User management platform with authentication, profiles and role-based access (Admin and User), available in Portuguese and English.

![C#](https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=c-sharp&logoColor=white) ![.NET](https://img.shields.io/badge/.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![ASP.NET Core](https://img.shields.io/badge/ASP.NET_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![EF Core](https://img.shields.io/badge/EF_Core-512BD4?style=for-the-badge&logo=dotnet&logoColor=white) ![SQLite](https://img.shields.io/badge/SQLite-003B57?style=for-the-badge&logo=sqlite&logoColor=white) ![JWT](https://img.shields.io/badge/JWT-000000?style=for-the-badge&logo=jsonwebtokens&logoColor=white) ![Swagger](https://img.shields.io/badge/Swagger-85EA2D?style=for-the-badge&logo=swagger&logoColor=black) ![xUnit](https://img.shields.io/badge/xUnit-5E1F87?style=for-the-badge&logo=dotnet&logoColor=white)

![Angular](https://img.shields.io/badge/Angular_22-DD0031?style=for-the-badge&logo=angular&logoColor=white) ![TypeScript](https://img.shields.io/badge/TypeScript-007ACC?style=for-the-badge&logo=typescript&logoColor=white) ![Tailwind CSS](https://img.shields.io/badge/Tailwind_CSS-38B2AC?style=for-the-badge&logo=tailwind-css&logoColor=white) ![Sass](https://img.shields.io/badge/Sass-CC6699?style=for-the-badge&logo=sass&logoColor=white)

## Default admin

Created automatically on the first run (section `SeedAdmin` in `IdentityHubServer/src/IdentityHub.Api/appsettings.json`):

- Email: `admin@identityhub.dev`
- Password: `Admin@123`

Change these values before using outside development.

## Server (`IdentityHubServer`)

```
cd IdentityHubServer
dotnet restore
dotnet build
dotnet test
dotnet run --project src/IdentityHub.Api
```

API at `http://localhost:5000` (Swagger at `/swagger`). The SQLite database (`app.db`), the `Admin` and `User` roles and the admin user are created on startup.

## Client (`IdentityHubClient`)

```
cd IdentityHubClient
npm install
npm start
```

App at `http://localhost:4200`.

## Password reset

By default (`Email:Provider = Log`) the reset link is not emailed: it is written to the API console log.

To send real emails, set `Email:Provider` to `Smtp` and fill in `Host`, `Port`, `UseSsl`, `FromAddress` and `FromName` in the `Email` section. Never put the SMTP username and password in `appsettings.json`; provide them with user-secrets:

```
cd IdentityHubServer
dotnet user-secrets set "Email:Username" "<username>" --project src/IdentityHub.Api
dotnet user-secrets set "Email:Password" "<password>" --project src/IdentityHub.Api
```

or with the environment variables `Email__Username` and `Email__Password`.

## Sessions

Each login starts a session. The refresh tokens issued for it share one session id, which stays the same across token rotation, and the access token carries it in the `sid` claim. Logging out ends the whole session.

- `GET /api/sessions`: active sessions of the signed-in user (device, IP, login time, last use), current one first.
- `DELETE /api/sessions/{sessionId}`: ends one of your sessions (404 if it is not yours or does not exist).
- `DELETE /api/sessions/others`: ends every session except the current one.

Ending a session revokes its refresh tokens, but its current access token stays valid until it expires (15 minutes by default), because the API does not check the database on every request.

## Audit log

Sensitive identity and access actions are written to the `AuditLogs` table: who did it (actor), who it was done to (target), when, from which IP and user agent, whether it succeeded, and a short detail.

Recorded events: `Register`, `LoginSuccess`, `LoginFailed`, `Logout`, `ProfileUpdated`, `RoleAssigned`, `RoleRemoved`, `UserActivated`, `UserDeactivated`, `PasswordResetRequested`, `PasswordReset`, `SessionRevoked`, `OtherSessionsRevoked`. Failed attempts are recorded too (for example a blocked removal of the last admin).

- Passwords, access/refresh/reset tokens, hashes and request bodies are never stored. Details hold only short text such as a role name, the names of the changed profile fields or an error code.
- Recording is best effort: if writing the audit entry fails, the error is logged and the original operation still completes.

Endpoints (Admin only):

- `GET /api/audit-logs`: paged list, newest first. Query parameters: `search` (actor or target email), `action`, `succeeded`, `from`, `to`, `page`, `pageSize` (1–100).
- `GET /api/audit-logs/actions`: the available action names.

In the client, admins see it on the **Audit** page.
