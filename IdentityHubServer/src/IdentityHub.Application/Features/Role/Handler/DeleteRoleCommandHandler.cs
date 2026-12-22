using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Role.Handler;

public class DeleteRoleCommandHandler(
    IRoleService roleService,
    IPermissionService permissions,
    IPrivilegePolicy privilege,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<DeleteRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(DeleteRoleCommand command, CancellationToken cancellationToken)
    {
        var role = await roleService.FindRoleByIdAsync(command.RoleId, cancellationToken);
        if (role is null)
        {
            return Result<Unit>.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        var entry = new AuditEntry(
            AuditAction.RoleDeleted, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent, role.Name, true);

        var actor = new PrivilegeActor(command.ActorUserId, command.ActorRoles, command.IpAddress, command.UserAgent);
        var allowed = await privilege.EnsureCanChangeRoleAsync(actor, [role.Name], RoleOperations.Delete, cancellationToken);

        if (allowed.IsSuccess)
        {
            allowed = await privilege.EnsureOwnsAsync(
                actor, role.Permissions, PrivilegeOperation.DeleteRole, null, cancellationToken);
        }

        if (!allowed.IsSuccess)
        {
            return Result<Unit>.Failure(allowed.Kind!.Value, allowed.Error!, allowed.Code!);
        }

        IReadOnlyList<string> affected = [];

        var result = await transaction.ExecuteAsync(
            async token =>
            {
                affected = await versions.IncrementForRoleAsync(role.Id, token);

                return await ExecuteAsync(role, token);
            },
            _ => entry,
            cancellationToken);

        if (result.IsSuccess)
        {
            permissions.Invalidate();

            foreach (var userId in affected)
            {
                sessions.InvalidateUser(userId);
            }
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(RoleDto role, CancellationToken cancellationToken)
    {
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

        var deleted = await roleService.DeleteRoleAsync(role.Id, cancellationToken);

        if (!deleted.IsSuccess)
        {
            return Result<Unit>.Failure(deleted.Kind!.Value, deleted.Error!, deleted.Code!);
        }

        return Result<Unit>.Success(Unit.Value);
    }
}
