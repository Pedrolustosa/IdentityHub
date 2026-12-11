using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class SetupTwoFactorCommandHandler(IIdentityService identity)
    : ICommandHandler<SetupTwoFactorCommand, TwoFactorSetupResponse>
{
    public async Task<Result<TwoFactorSetupResponse>> HandleAsync(
        SetupTwoFactorCommand command, CancellationToken cancellationToken)
    {
        var status = await identity.GetTwoFactorStatusAsync(command.UserId);

        if (status.Enabled)
        {
            return Result<TwoFactorSetupResponse>.Failure(
                ErrorKind.Conflict, "Two-factor authentication is already enabled.", ErrorCodes.TwoFactorAlreadyEnabled);
        }

        var setup = await identity.ResetAuthenticatorAsync(command.UserId);

        return setup is null
            ? Result<TwoFactorSetupResponse>.Failure(ErrorKind.NotFound, "User not found.")
            : Result<TwoFactorSetupResponse>.Success(new TwoFactorSetupResponse(setup.SharedKey, setup.OtpAuthUri));
    }
}
