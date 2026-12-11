using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class LoginCommandHandler(
    IIdentityService identity,
    ITokenService tokens,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit)
    : ICommandHandler<LoginCommand, LoginResponse>
{
    private const string InvalidCredentials = "invalid_credentials";

    public async Task<Result<LoginResponse>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByEmailAsync(command.Email);

        if (user is null || !await identity.CheckPasswordAsync(user.Id, command.Password))
        {
            await RecordAsync(command, user?.Id, user?.Email ?? command.Email, InvalidCredentials, false, cancellationToken);
            return Result<LoginResponse>.Failure(ErrorKind.Unauthorized, "Invalid email or password.");
        }

        if (!await identity.IsActiveAsync(user.Id))
        {
            await RecordAsync(command, user.Id, user.Email, ErrorCodes.AccountDeactivated, false, cancellationToken);
            return Result<LoginResponse>.Failure(
                ErrorKind.Forbidden, "Account is deactivated.", ErrorCodes.AccountDeactivated);
        }

        if (user.TwoFactorEnabled)
        {
            return Result<LoginResponse>.Success(LoginResponse.TwoFactorRequired(tokens.CreateChallengeToken(user.Id)));
        }

        var response = await tokenIssuer.IssueAsync(
            user, Guid.NewGuid(), DateTime.UtcNow, command.UserAgent, command.IpAddress, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await RecordAsync(command, user.Id, user.Email, null, true, cancellationToken);

        return Result<LoginResponse>.Success(LoginResponse.Authenticated(response));
    }

    private Task RecordAsync(
        LoginCommand command, string? userId, string? email, string? details, bool succeeded, CancellationToken cancellationToken)
    {
        var action = succeeded ? AuditAction.LoginSuccess : AuditAction.LoginFailed;

        return audit.TryRecordAsync(
            new AuditEntry(action, userId, email, null, null, command.IpAddress, command.UserAgent, details, succeeded),
            cancellationToken);
    }
}
