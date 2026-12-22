using System.Security.Cryptography;
using IdentityHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Infrastructure.Identity;

public sealed class TotpKeyProtection(AppDbContext context, TotpKeyCipher cipher, ILogger<TotpKeyProtection> logger)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var legacy = await context.UserTokens
            .Where(token => token.LoginProvider == ProtectedUserStore.InternalLoginProvider
                && token.Name == ProtectedUserStore.AuthenticatorKeyName
                && token.Value != null
                && !token.Value.StartsWith(TotpKeyCipher.Prefix))
            .ToListAsync(cancellationToken);

        var protectedCount = 0;
        var failed = 0;

        foreach (var token in legacy)
        {
            try
            {
                token.Value = cipher.Protect(token.Value!);
                protectedCount++;
            }
            catch (CryptographicException)
            {
                failed++;
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();

        if (legacy.Count > 0)
        {
            logger.LogInformation("TOTP_KEYS_PROTECTED count={Count} failed={Failed}", protectedCount, failed);
        }

        return protectedCount;
    }
}
