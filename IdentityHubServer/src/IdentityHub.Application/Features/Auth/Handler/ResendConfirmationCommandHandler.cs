using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Auth.Handler;

public class ResendConfirmationCommandHandler(
    IIdentityService identity, IRegistrationPolicy policy, IEmailDispatcher emails)
    : ICommandHandler<ResendConfirmationCommand, MessageResponse>
{
    public const string GenericMessage =
        "If the email belongs to an account waiting for confirmation, a new link has been sent.";

    public async Task<Result<MessageResponse>> HandleAsync(
        ResendConfirmationCommand command, CancellationToken cancellationToken)
    {
        if (policy.RequireEmailConfirmation
            && await identity.FindByEmailAsync(command.Email) is { EmailConfirmed: false } user
            && await identity.GenerateEmailConfirmationTokenAsync(user.Id) is { } token)
        {
            emails.Enqueue(EmailMessage.EmailConfirmation(user.Email, user.Id, token, command.Language));
        }

        return Result<MessageResponse>.Success(new MessageResponse(GenericMessage));
    }
}
