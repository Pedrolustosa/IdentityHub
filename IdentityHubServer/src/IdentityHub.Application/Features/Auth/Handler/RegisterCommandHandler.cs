using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class RegisterCommandHandler(IIdentityService identity, IAuditService audit) : ICommandHandler<RegisterCommand, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        var result = await identity.CreateUserAsync(
            command.FullName, command.Email, command.PhoneNumber, command.Password, command.Role.ToString());

        if (result.IsSuccess)
        {
            var user = result.Value!;

            await audit.TryRecordAsync(
                new AuditEntry(
                    AuditAction.Register, user.Id, user.Email, null, null,
                    command.IpAddress, command.UserAgent, command.Role.ToString(), true),
                cancellationToken);
        }

        return result;
    }
}
