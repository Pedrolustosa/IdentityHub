using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Role.Handler;

public class UpdateRoleCommandHandler(
    IRoleService roleService,
    IPermissionService permissions,
    IPrivilegePolicy privilege,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<UpdateRoleCommand, RoleDto>
{
    public async Task<Result<RoleDto>> HandleAsync(UpdateRoleCommand command, CancellationToken cancellationToken)
    {
        var name = command.Name.Trim();
        var entry = new AuditEntry(
            AuditAction.RoleUpdated, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent, name, true);

        var allowed = await EnsureAllowedAsync(command, name, cancellationToken);

        if (!allowed.IsSuccess)
        {
            return Result<RoleDto>.Failure(allowed.Kind!.Value, allowed.Error!, allowed.Code!);
        }

        IReadOnlyList<string> affected = [];

        var result = await transaction.ExecuteAsync(
            async token =>
            {
                var before = await roleService.FindRoleByIdAsync(command.RoleId, token);
                var updated = await ExecuteAsync(command, before, name, token);

                if (updated.IsSuccess && before!.Name != updated.Value!.Name)
                {
                    affected = await versions.IncrementForRoleAsync(command.RoleId, token);
                }

                return updated;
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

    private async Task<Result> EnsureAllowedAsync(UpdateRoleCommand command, string name, CancellationToken cancellationToken)
    {
        var current = await roleService.FindRoleByIdAsync(command.RoleId, cancellationToken);

        if (current is null)
        {
            return Result.Success();
        }

        var actor = new PrivilegeActor(command.ActorUserId, command.ActorRoles, command.IpAddress, command.UserAgent);
        var makesRequestable = command.IsRequestable && !current.IsRequestable;

        if (!string.Equals(current.Name, name, StringComparison.Ordinal))
        {
            var rename = await privilege.EnsureCanChangeRoleAsync(
                actor, [current.Name, name], RoleOperations.Rename, cancellationToken);

            if (!rename.IsSuccess)
            {
                return rename;
            }
        }

        if (!makesRequestable)
        {
            return Result.Success();
        }

        var requestable = await privilege.EnsureCanChangeRoleAsync(
            actor, [current.Name], RoleOperations.MakeRequestable, cancellationToken);

        return requestable.IsSuccess
            ? await privilege.EnsureOwnsAsync(
                actor, current.Permissions, PrivilegeOperation.MakeRoleRequestable, null, cancellationToken)
            : requestable;
    }

    private async Task<Result<RoleDto>> ExecuteAsync(
        UpdateRoleCommand command, RoleDto? role, string name, CancellationToken cancellationToken)
    {
        if (role is null)
        {
            return Result<RoleDto>.Failure(ErrorKind.NotFound, "Role not found.", ErrorCodes.RoleNotFound);
        }

        var description = RoleRules.NormalizeDescription(command.Description);

        if (role.IsSystem && !IsRequestabilityOnlyChange(role, name, description))
        {
            return Result<RoleDto>.Failure(
                ErrorKind.Conflict, "System roles cannot be changed.", ErrorCodes.SystemRoleProtected);
        }

        var invalid = RoleRules.ValidateRequestable(command.IsRequestable, command.MaxGrantHours, role.CanBeRequestable);

        if (invalid is not null)
        {
            return Result<RoleDto>.Failure(invalid.Kind!.Value, invalid.Error!, invalid.Code!);
        }

        if (await roleService.RoleNameExistsAsync(name, role.Id, cancellationToken))
        {
            return Result<RoleDto>.Failure(ErrorKind.Conflict, "A role with this name already exists.", ErrorCodes.RoleNameInUse);
        }

        return await roleService.UpdateRoleAsync(
            role.Id,
            role.IsSystem ? role.Name : name,
            role.IsSystem ? role.Description : description,
            command.IsRequestable,
            RoleRules.NormalizeMaxGrantHours(command.IsRequestable, command.MaxGrantHours),
            cancellationToken);
    }

    private static bool IsRequestabilityOnlyChange(RoleDto role, string name, string? description)
    {
        return role.CanBeRequestable
            && string.Equals(role.Name, name, StringComparison.Ordinal)
            && string.Equals(role.Description, description, StringComparison.Ordinal);
    }
}
