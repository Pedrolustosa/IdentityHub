using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class LoginCommandHandler(
    IIdentityService identity,
    ITokenService tokens,
    AuthTokenIssuer tokenIssuer,
    IRefreshTokenRepository refreshTokens,
    IAuditService audit,
    IRegistrationPolicy registration)
    : ICommandHandler<LoginCommand, LoginResponse>
{
    public async Task<Result<LoginResponse>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByEmailAsync(command.Email);

        if (user is null)
        {
            identity.VerifyDecoyPassword(command.Password);
            return await RejectAsync(command, null, ErrorCodes.InvalidCredentials, cancellationToken);
        }

        if (await identity.IsLockedOutAsync(user.Id))
        {
            identity.VerifyDecoyPassword(command.Password);
            return await RejectAsync(command, user, ErrorCodes.LockedOut, cancellationToken);
        }

        if (!await identity.CheckPasswordAsync(user.Id, command.Password))
        {
            await identity.RecordAccessFailedAsync(user.Id);
            return await RejectAsync(command, user, ErrorCodes.InvalidCredentials, cancellationToken);
        }

        if (!await identity.IsActiveAsync(user.Id))
        {
            await RecordAsync(command, user.Id, user.Email, ErrorCodes.AccountDeactivated, false, cancellationToken);
            return Result<LoginResponse>.Failure(
                ErrorKind.Forbidden, "Account is deactivated.", ErrorCodes.AccountDeactivated);
        }

        if (MustConfirmEmail(user))
        {
            await RecordAsync(command, user.Id, user.Email, ErrorCodes.EmailNotConfirmed, false, cancellationToken);
            return Result<LoginResponse>.Failure(
                ErrorKind.Forbidden, "The email address has not been confirmed.", ErrorCodes.EmailNotConfirmed);
        }

        if (user.TwoFactorEnabled)
        {
            return Result<LoginResponse>.Success(LoginResponse.TwoFactorRequired(tokens.CreateChallengeToken(user.Id)));
        }

        await identity.ResetAccessFailedCountAsync(user.Id);

        var issued = await tokenIssuer.IssueAsync(
            user, Guid.NewGuid(), DateTime.UtcNow, command.UserAgent, command.IpAddress, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        await RecordAsync(command, user.Id, user.Email, null, true, cancellationToken);

        return Result<LoginResponse>.Success(LoginResponse.Authenticated(issued.Response));
    }

    private async Task<Result<LoginResponse>> RejectAsync(
        LoginCommand command, UserDto? user, string reason, CancellationToken cancellationToken)
    {
        await RecordAsync(command, user?.Id, user?.Email ?? command.Email, reason, false, cancellationToken);
        return Result<LoginResponse>.Failure(
            ErrorKind.Unauthorized, "Invalid email or password.", ErrorCodes.InvalidCredentials);
    }

    private bool MustConfirmEmail(UserDto user) =>
        registration.RequireEmailConfirmation
        && !user.EmailConfirmed
        && !user.Roles.Contains(Roles.Admin, StringComparer.OrdinalIgnoreCase);

    private Task RecordAsync(
        LoginCommand command, string? userId, string? email, string? details, bool succeeded, CancellationToken cancellationToken)
    {
        var action = succeeded ? AuditAction.LoginSuccess : AuditAction.LoginFailed;

        return audit.TryRecordAsync(
            new AuditEntry(action, userId, email, null, null, command.IpAddress, command.UserAgent, details, succeeded),
            cancellationToken);
    }
}
