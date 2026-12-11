using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class LogoutCommandHandler(IRefreshTokenRepository refreshTokens, IAuditService audit)
    : ICommandHandler<LogoutCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        var stored = await refreshTokens.GetByTokenAsync(command.RefreshToken, cancellationToken);

        if (stored is not null && stored.UserId == command.UserId && stored.IsActive)
        {
            await refreshTokens.RevokeSessionAsync(command.UserId, stored.SessionId, cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.Logout, command.UserId, null, null, null, command.IpAddress, command.UserAgent, null, true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
