using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Role;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class RegisterCommandHandler(
    IAccountService accountService, ICredentialService credentialService, IRegistrationPolicy policy, IEmailDispatcher emails, IAuditService audit)
    : ICommandHandler<RegisterCommand, RegistrationOutcome>
{
    public const string PendingMessage = "If the email can be used, instructions have been sent to it.";
    public const string ClosedMessage = "Public registration is closed. Ask an administrator for an account.";

    public async Task<Result<RegistrationOutcome>> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        if (!policy.PublicEnabled)
        {
            return Result<RegistrationOutcome>.Failure(ErrorKind.Forbidden, ClosedMessage, ErrorCodes.RegistrationClosed);
        }

        var role = RoleRules.FindPublicRole(policy, command.Role);

        if (role is null)
        {
            return Result<RegistrationOutcome>.Failure(
                ErrorKind.Forbidden, "This role cannot be chosen at registration.", ErrorCodes.RoleNotAllowed);
        }

        return policy.RequireEmailConfirmation
            ? await RegisterPendingAsync(command, role, cancellationToken)
            : await RegisterAsync(command, role, cancellationToken);
    }

    private async Task<Result<RegistrationOutcome>> RegisterAsync(
        RegisterCommand command, string role, CancellationToken cancellationToken)
    {
        var result = await accountService.CreateUserAsync(
            command.FullName, command.Email, command.PhoneNumber, command.Password, role);

        if (!result.IsSuccess)
        {
            return Result<RegistrationOutcome>.Failure(result.Kind!.Value, result.Error!, result.Code!);
        }

        await RecordRegisterAsync(command, result.Value!, role, cancellationToken);

        return Result<RegistrationOutcome>.Success(RegistrationOutcome.Created(result.Value!));
    }

    private async Task<Result<RegistrationOutcome>> RegisterPendingAsync(
        RegisterCommand command, string role, CancellationToken cancellationToken)
    {
        var password = await credentialService.ValidatePasswordAsync(command.Password);

        if (!password.IsSuccess)
        {
            return Result<RegistrationOutcome>.Failure(password.Kind!.Value, password.Error!, password.Code!);
        }

        var existing = await accountService.FindByEmailAsync(command.Email);

        if (existing is null)
        {
            var created = await accountService.CreateUserAsync(
                command.FullName, command.Email, command.PhoneNumber, command.Password, role);

            if (created.IsSuccess)
            {
                var user = created.Value!;
                var token = await accountService.GenerateEmailConfirmationTokenAsync(user.Id);

                if (token is not null)
                {
                    emails.Enqueue(EmailMessage.EmailConfirmation(user.Email, user.Id, token, command.Language));
                }

                await RecordRegisterAsync(command, user, role, cancellationToken);

                return Result<RegistrationOutcome>.Success(RegistrationOutcome.Accepted(PendingMessage));
            }

            if (created.Kind != ErrorKind.Conflict)
            {
                return Result<RegistrationOutcome>.Failure(created.Kind!.Value, created.Error!, created.Code!);
            }

            existing = await accountService.FindByEmailAsync(command.Email);

            if (existing is null)
            {
                return Result<RegistrationOutcome>.Failure(created.Kind.Value, created.Error!, created.Code!);
            }
        }

        credentialService.HashDecoyPassword(command.Password);
        emails.Enqueue(EmailMessage.RegistrationAttempt(existing.Email, command.Language));

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.RegistrationAttemptExistingEmail, null, null, existing.Id, EmailMask.Mask(existing.Email),
                command.IpAddress, command.UserAgent, null, false),
            cancellationToken);

        return Result<RegistrationOutcome>.Success(RegistrationOutcome.Accepted(PendingMessage));
    }

    private Task RecordRegisterAsync(RegisterCommand command, UserDto user, string role, CancellationToken cancellationToken) =>
        audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.Register, user.Id, user.Email, null, null,
                command.IpAddress, command.UserAgent, role, true),
            cancellationToken);
}
