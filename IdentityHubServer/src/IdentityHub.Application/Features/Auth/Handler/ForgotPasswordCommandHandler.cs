using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ForgotPasswordCommandHandler(IIdentityService identity, IEmailService email, IAuditService audit)
    : ICommandHandler<ForgotPasswordCommand, MessageResponse>
{
    private const string GenericMessage = "If the email is registered, a password reset link has been sent.";

    public async Task<Result<MessageResponse>> HandleAsync(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.FindByEmailAsync(command.Email);
        var sent = false;

        if (user is not null)
        {
            var token = await identity.GeneratePasswordResetTokenAsync(user.Id);

            if (token is not null)
            {
                await email.SendPasswordResetAsync(user.Email, token, command.Language, cancellationToken);
                sent = true;
            }
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.PasswordResetRequested,
                user?.Id,
                user?.Email ?? command.Email,
                null,
                null,
                command.IpAddress,
                command.UserAgent,
                sent ? null : "unknown_email",
                sent),
            cancellationToken);

        return Result<MessageResponse>.Success(new MessageResponse(GenericMessage));
    }
}
