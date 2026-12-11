using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;

namespace IdentityHub.Application.Features.Auth.Handler;

public class LoginCommandHandler(
    IIdentityService identity,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens)
    : ICommandHandler<LoginCommand, AuthResponse>
{
    public async Task<Result<AuthResponse>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByEmailAsync(command.Email);

        if (user is null || !await identity.CheckPasswordAsync(user.Id, command.Password))
        {
            return Result<AuthResponse>.Failure(ErrorKind.Unauthorized, "Invalid email or password.");
        }

        if (!await identity.IsActiveAsync(user.Id))
        {
            return Result<AuthResponse>.Failure(
                ErrorKind.Forbidden, "Account is deactivated.", ErrorCodes.AccountDeactivated);
        }

        var response = await tokenIssuer.IssueAsync(
            user, Guid.NewGuid(), DateTime.UtcNow, command.UserAgent, command.IpAddress, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        return Result<AuthResponse>.Success(response);
    }
}
