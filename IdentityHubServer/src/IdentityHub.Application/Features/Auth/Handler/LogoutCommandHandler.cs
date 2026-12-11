using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Commands;

namespace IdentityHub.Application.Features.Auth.Handler;

public class LogoutCommandHandler(IRefreshTokenRepository refreshTokens) : ICommandHandler<LogoutCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(LogoutCommand command, CancellationToken cancellationToken)
    {
        var stored = await refreshTokens.GetByTokenAsync(command.RefreshToken, cancellationToken);

        if (stored is not null && stored.UserId == command.UserId && stored.IsActive)
        {
            await refreshTokens.RevokeSessionAsync(command.UserId, stored.SessionId, cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}
