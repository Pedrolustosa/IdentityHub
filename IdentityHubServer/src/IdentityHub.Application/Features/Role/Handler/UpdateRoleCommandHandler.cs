using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Role.Handler;

public class UpdateRoleCommandHandler(IIdentityService identity, IPermissionService permissions, IAuditService audit)
    : ICommandHandler<UpdateRoleCommand, RoleDto>
{
    public async Task<Result<RoleDto>> HandleAsync(UpdateRoleCommand command, CancellationToken cancellationToken)
    {
        var name = command.Name.Trim();
        var result = await ExecuteAsync(command, name, cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.RoleUpdated, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent,
                result.IsSuccess ? name : result.FailureDetails(name), result.IsSuccess),
            cancellationToken);

        return result;
    }

    private async Task<Result<RoleDto>> ExecuteAsync(UpdateRoleCommand command, string name, CancellationToken cancellationToken)
    {
        var role = await identity.FindRoleByIdAsync(command.RoleId, cancellationToken);

        if (role is null)
        {
            return Result<RoleDto>.Failure(ErrorKind.NotFound, "Role not found.");
        }

        if (role.IsSystem)
        {
            return Result<RoleDto>.Failure(
                ErrorKind.Conflict, "System roles cannot be changed.", ErrorCodes.SystemRoleProtected);
        }

        if (await identity.RoleNameExistsAsync(name, role.Id, cancellationToken))
        {
            return Result<RoleDto>.Failure(ErrorKind.Conflict, "A role with this name already exists.", ErrorCodes.RoleNameInUse);
        }

        var result = await identity.UpdateRoleAsync(role.Id, name, RoleRules.NormalizeDescription(command.Description), cancellationToken);

        if (result.IsSuccess)
        {
            permissions.Invalidate();
        }

        return result;
    }
}
