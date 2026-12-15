using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Sessions;

public class SessionStateReader(AppDbContext context, TimeProvider timeProvider) : ISessionStateReader
{
    public async Task<SessionState> ReadAsync(string userId, Guid sessionId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var state = await context.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new SessionState(
                user.LockoutEnd == null || user.LockoutEnd != IdentityService.DeactivatedUntil,
                user.TokenVersion,
                context.RefreshTokens.Any(token =>
                    token.UserId == user.Id
                    && token.SessionId == sessionId
                    && token.RevokedAt == null
                    && token.ExpiresAt > now)))
            .FirstOrDefaultAsync(cancellationToken);

        return state ?? new SessionState(false, 0, false);
    }
}
