# IdentityHub

User management platform with authentication, profiles and role-based access (Admin and User), available in Portuguese and English.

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
