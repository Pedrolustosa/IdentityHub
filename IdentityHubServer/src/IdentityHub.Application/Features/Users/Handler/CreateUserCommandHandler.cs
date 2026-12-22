using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class CreateUserCommandHandler(
    IUserProvisioningService provisioning,
    IRoleService roleService,
    IPrivilegePolicy privilege,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<CreateUserCommand, UserListItemDto>
{
    public const int MaxRoleNameLength = 256;

    public async Task<Result<UserListItemDto>> HandleAsync(CreateUserCommand command, CancellationToken cancellationToken)
    {
        var roles = command.Roles
            .Select(role => role?.Trim() ?? string.Empty)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var entry = new AuditEntry(
            AuditAction.UserCreatedByAdmin, command.CurrentUserId, null, null, EmailMask.Mask(command.Email),
            command.IpAddress, command.UserAgent, $"roles {string.Join(',', roles)}", true);

        if (roles.Count == 0 || roles.Any(role => role.Length is 0 or > MaxRoleNameLength))
        {
            var invalid = Result<UserListItemDto>.Failure(ErrorKind.Validation, "Role not found.", ErrorCodes.RoleNotFound);
            await failures.RecordAsync(invalid, entry with { Details = null }, cancellationToken);
            return invalid;
        }

        if (RoleRules.ContainsAdmin(roles) && !command.ActorIsAdmin)
        {
            var restricted = Result<UserListItemDto>.Failure(
                ErrorKind.Forbidden, "Only admins can assign the Admin role.", ErrorCodes.AdminRoleRestricted);
            await failures.RecordAsync(restricted, entry, cancellationToken);
            return restricted;
        }

        var catalog = await roleService.ListRolesAsync(cancellationToken);

        foreach (var role in roles)
        {
            var permissions = RoleRules.IsAdmin(role)
                ? Permissions.All
                : catalog.FirstOrDefault(item => string.Equals(item.Name, role, StringComparison.OrdinalIgnoreCase))?.Permissions;

            if (permissions is null)
            {
                var missing = Result<UserListItemDto>.Failure(ErrorKind.Validation, "Role not found.", ErrorCodes.RoleNotFound);
                await failures.RecordAsync(missing, entry, cancellationToken);
                return missing;
            }

            var grant = await privilege.EnsureCanGrantPermanentlyAsync(
                command.CurrentUserId,
                command.ActorRoles,
                permissions,
                null,
                command.IpAddress,
                command.UserAgent,
                role,
                cancellationToken);

            if (!grant.IsSuccess)
            {
                return Result<UserListItemDto>.Failure(grant.Kind!.Value, grant.Error!, grant.Code!);
            }
        }

        var result = await transaction.ExecuteAsync(
            _ => provisioning.CreateWithPendingPasswordAsync(
                command.FullName.Trim(), command.Email.Trim(), command.PhoneNumber, command.Password, roles),
            user => entry with { TargetUserId = user.Id, Details = $"roles {string.Join(',', user.Roles)}" },
            cancellationToken);

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }
}
