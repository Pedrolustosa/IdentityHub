using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Role.Handler;

public class CreateRoleCommandHandler(
    IRoleService roleService, IPrivilegePolicy privilege, IAuditedTransaction transaction, IAuditFailureRecorder failures)
    : ICommandHandler<CreateRoleCommand, RoleDto>
{
    public async Task<Result<RoleDto>> HandleAsync(CreateRoleCommand command, CancellationToken cancellationToken)
    {
        var name = command.Name.Trim();
        var entry = new AuditEntry(
            AuditAction.RoleCreated, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent, name, true);

        var allowed = await privilege.EnsureCanChangeRoleAsync(
            new PrivilegeActor(command.ActorUserId, command.ActorRoles, command.IpAddress, command.UserAgent),
            [name],
            RoleOperations.Create,
            cancellationToken);

        if (!allowed.IsSuccess)
        {
            return Result<RoleDto>.Failure(allowed.Kind!.Value, allowed.Error!, allowed.Code!);
        }

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, name, token), _ => entry, cancellationToken);

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<RoleDto>> ExecuteAsync(CreateRoleCommand command, string name, CancellationToken cancellationToken)
    {
        var invalid = RoleRules.ValidateRequestable(command.IsRequestable, command.MaxGrantHours, true);

        if (invalid is not null)
        {
            return Result<RoleDto>.Failure(invalid.Kind!.Value, invalid.Error!, invalid.Code!);
        }

        if (await roleService.RoleNameExistsAsync(name, null, cancellationToken))
        {
            return Result<RoleDto>.Failure(ErrorKind.Conflict, "A role with this name already exists.", ErrorCodes.RoleNameInUse);
        }

        return await roleService.CreateRoleAsync(
            name,
            RoleRules.NormalizeDescription(command.Description),
            command.IsRequestable,
            RoleRules.NormalizeMaxGrantHours(command.IsRequestable, command.MaxGrantHours),
            cancellationToken);
    }
}
