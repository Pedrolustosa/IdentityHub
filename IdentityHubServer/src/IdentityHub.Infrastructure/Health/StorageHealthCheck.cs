using IdentityHub.Infrastructure.Oidc;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Security;
using IdentityHub.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Health;

public class StorageHealthCheck(AppDbContext context, OidcKeyStore oidc, DataProtectionPaths dataProtection) : ReadinessCheck
{
    protected override Task<string?> CheckAsync(CancellationToken cancellationToken)
    {
        var database = new SqliteConnectionStringBuilder(context.Database.GetConnectionString()).DataSource;

        return Task.FromResult(
            !DirectoryProbe.CanWrite(Path.GetDirectoryName(Path.GetFullPath(database))!)
                ? "The database folder is not writable."
            : !DirectoryProbe.CanWrite(oidc.Folder) ? "The key folder is not writable."
            : !DirectoryProbe.CanWrite(dataProtection.KeysPath) ? "The data protection key folder is not writable."
            : null);
    }
}
