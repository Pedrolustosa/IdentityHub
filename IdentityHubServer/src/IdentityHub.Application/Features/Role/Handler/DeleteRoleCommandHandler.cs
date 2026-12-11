using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Role.Handler;

public class DeleteRoleCommandHandler(IIdentityService identity, IPermissionService permissions, IAuditService audit)
    : ICommandHandler<DeleteRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await identity.FindRoleByIdAsync(command.RoleId, cancellationToken);
        var result = await ExecuteAsync(role, cancellationToken);

        if (role is not null)
        {
            await audit.TryRecordAsync(
                new AuditEntry(
                    AuditAction.RoleDeleted, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent,
                    result.IsSuccess ? role.Name : result.FailureDetails(role.Name), result.IsSuccess),
                cancellationToken);
        }

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(RoleDto? role, CancellationToken cancellationToken)
    {
        if (role is null)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "Role not found.");
        }

        if (role.IsSystem)
        {
            return Result<Unit>.Failure(ErrorKind.Conflict, "System roles cannot be deleted.", ErrorCodes.SystemRoleProtected);
        }

        if (role.UserCount > 0)
        {
            return Result<Unit>.Failure(
                ErrorKind.Conflict,
                $"The role is assigned to {role.UserCount} user(s) and cannot be deleted.",
                ErrorCodes.RoleInUse);
        }

        var deleted = await identity.DeleteRoleAsync(role.Id, cancellationToken);

        if (!deleted.IsSuccess)
        {
            return Result<Unit>.Failure(deleted.Kind!.Value, deleted.Error!, deleted.Code);
        }

        permissions.Invalidate();

        return Result<Unit>.Success(Unit.Value);
    }
}
