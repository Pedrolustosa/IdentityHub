using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ConfirmEmailCommandHandler(IAccountService accountService, IAuditService audit)
    : ICommandHandler<ConfirmEmailCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        var confirmed = await accountService.ConfirmEmailAsync(command.UserId, command.Token);

        if (!confirmed.IsSuccess)
        {
            return Result<Unit>.Failure(
                ErrorKind.Validation, "Invalid or expired confirmation link.", ErrorCodes.InvalidConfirmationToken);
        }

        var user = confirmed.Value!;

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.EmailConfirmed, user.Id, EmailMask.Mask(user.Email), null, null,
                command.IpAddress, command.UserAgent, null, true),
            cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
