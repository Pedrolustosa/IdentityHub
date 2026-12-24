FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project and lock files first, so the restore layer is reused until a dependency changes.
COPY Directory.*.props ./
COPY src/IdentityHub.Api/IdentityHub.Api.csproj src/IdentityHub.Api/packages.lock.json src/IdentityHub.Api/
COPY src/IdentityHub.Application/IdentityHub.Application.csproj src/IdentityHub.Application/packages.lock.json src/IdentityHub.Application/
COPY src/IdentityHub.Domain/IdentityHub.Domain.csproj src/IdentityHub.Domain/packages.lock.json src/IdentityHub.Domain/
COPY src/IdentityHub.Infrastructure/IdentityHub.Infrastructure.csproj src/IdentityHub.Infrastructure/packages.lock.json src/IdentityHub.Infrastructure/
RUN dotnet restore --locked-mode src/IdentityHub.Api/IdentityHub.Api.csproj

COPY . .
RUN dotnet publish src/IdentityHub.Api/IdentityHub.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# Named volumes copy this ownership when they are first created.
RUN mkdir -p /data/db /data/keys /data/uploads && chown -R $APP_UID /data

ENV ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__Default="Data Source=/data/db/app.db" \
    DataProtection__KeysPath=/data/keys/dataprotection \
    Oidc__SigningKeyPath=/data/keys/oidc-signing.pem \
    Oidc__EncryptionKeyPath=/data/keys/oidc-encryption.pem \
    Storage__AvatarsPath=/data/uploads/avatars

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "IdentityHub.Api.dll"]
