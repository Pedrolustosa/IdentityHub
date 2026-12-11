using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class AssignRoleCommandHandler(IIdentityService identity, IAuditService audit) : ICommandHandler<AssignRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(AssignRoleCommand command, CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(command);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.RoleAssigned,
                command.CurrentUserId,
                null,
                command.UserId,
                null,
                command.IpAddress,
                command.UserAgent,
                result.IsSuccess ? command.Role : result.FailureDetails(command.Role),
                result.IsSuccess),
            cancellationToken);

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(AssignRoleCommand command)
    {
        var role = command.Role.Trim();

        if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase) && !command.ActorIsAdmin)
        {
            return Result<Unit>.Failure(
                ErrorKind.Conflict, "Only admins can assign the Admin role.", ErrorCodes.AdminRoleRestricted);
        }

        var result = await identity.AddToRoleAsync(command.UserId, role);

        return result.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code);
    }
}
