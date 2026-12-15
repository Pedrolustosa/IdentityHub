using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Auth.Handler;

public class RegisterCommandHandler(IIdentityService identity, IRegistrationPolicy policy, IAuditService audit)
    : ICommandHandler<RegisterCommand, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        var role = policy.SelfAssignableRoles.FirstOrDefault(
            name => string.Equals(name, command.Role, StringComparison.OrdinalIgnoreCase));

        if (role is null)
        {
            return Result<UserDto>.Failure(
                ErrorKind.Forbidden, "This role cannot be chosen at registration.", ErrorCodes.RoleNotAllowed);
        }

        var result = await identity.CreateUserAsync(
            command.FullName, command.Email, command.PhoneNumber, command.Password, role);

        if (result.IsSuccess)
        {
            var user = result.Value!;

            await audit.TryRecordAsync(
                new AuditEntry(
                    AuditAction.Register, user.Id, user.Email, null, null,
                    command.IpAddress, command.UserAgent, role, true),
                cancellationToken);
        }

        return result;
    }
}
