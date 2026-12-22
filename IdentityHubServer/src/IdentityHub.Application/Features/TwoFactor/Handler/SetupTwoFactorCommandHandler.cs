using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class SetupTwoFactorCommandHandler(ITwoFactorService twoFactorService, IAuditService audit)
    : ICommandHandler<SetupTwoFactorCommand, TwoFactorSetupResponse>
{
    public async Task<Result<TwoFactorSetupResponse>> HandleAsync(
        SetupTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var status = await twoFactorService.GetTwoFactorStatusAsync(command.UserId);

        if (status.Enabled)
        {
            return Result<TwoFactorSetupResponse>.Failure(
                ErrorKind.Conflict, "Two-factor authentication is already enabled.", ErrorCodes.TwoFactorAlreadyEnabled);
        }

        var setup = await twoFactorService.ResetAuthenticatorAsync(command.UserId);

        if (setup is null)
        {
            return Result<TwoFactorSetupResponse>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        await audit.TryRecordAsync(
            TwoFactorSupport.Entry(
                AuditAction.TwoFactorSetupStarted, command.UserId, command.UserAgent, command.IpAddress),
            cancellationToken);

        return Result<TwoFactorSetupResponse>.Success(new TwoFactorSetupResponse(setup.SharedKey, setup.OtpAuthUri));
    }
}
