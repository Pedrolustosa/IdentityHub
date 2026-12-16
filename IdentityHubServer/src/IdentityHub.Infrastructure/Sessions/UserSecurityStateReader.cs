using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Sessions;

public class UserSecurityStateReader(AppDbContext context) : IUserSecurityStateReader
{
    public async Task<UserSecurityState> ReadAsync(string userId, CancellationToken cancellationToken)
    {
        var state = await context.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new UserSecurityState(
                user.LockoutEnd != IdentityService.DeactivatedUntil,
                user.TokenVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return state ?? new UserSecurityState(false, 0);
    }
}
