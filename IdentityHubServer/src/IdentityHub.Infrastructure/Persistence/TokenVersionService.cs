using System.Linq.Expressions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Persistence;

public class TokenVersionService(AppDbContext context) : ITokenVersionService
{
    public Task IncrementForUserAsync(string userId, CancellationToken cancellationToken)
    {
        return IncrementAsync(context, user => user.Id == userId, cancellationToken);
    }

    public Task IncrementForAllAsync(CancellationToken cancellationToken)
    {
        return IncrementAsync(context, _ => true, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> IncrementForRoleAsync(string roleId, CancellationToken cancellationToken)
    {
        await IncrementAsync(
            context,
            user => context.UserRoles.Any(userRole => userRole.UserId == user.Id && userRole.RoleId == roleId),
            cancellationToken);

        return await context.UserRoles
            .Where(userRole => userRole.RoleId == roleId)
            .Select(userRole => userRole.UserId)
            .ToListAsync(cancellationToken);
    }

    internal static Task IncrementAsync(
        AppDbContext context, Expression<Func<ApplicationUser, bool>> users, CancellationToken cancellationToken)
    {
        return context.Users
            .Where(users)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(user => user.TokenVersion, user => user.TokenVersion + 1), cancellationToken);
    }
}
