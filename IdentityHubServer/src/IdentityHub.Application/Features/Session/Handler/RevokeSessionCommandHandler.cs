using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Session.Commands;

namespace IdentityHub.Application.Features.Session.Handler;

public class RevokeSessionCommandHandler(IRefreshTokenRepository refreshTokens)
    : ICommandHandler<RevokeSessionCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RevokeSessionCommand command, CancellationToken cancellationToken)
    {
        var revoked = await refreshTokens.RevokeSessionAsync(command.UserId, command.SessionId, cancellationToken);

        if (!revoked)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "Session not found.");
        }

        await refreshTokens.SaveChangesAsync(cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
