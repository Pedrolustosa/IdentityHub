using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class RemoveRoleCommandHandler(
    IIdentityService identity,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<RemoveRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RemoveRoleCommand command, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            AuditAction.RoleRemoved, command.CurrentUserId, null, command.UserId, null,
            command.IpAddress, command.UserAgent, command.Role, true);

        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, token), _ => entry, cancellationToken);

        if (result.IsSuccess)
        {
            sessions.InvalidateUser(command.UserId);
        }

        await failures.RecordAsync(result, entry, cancellationToken);

        return result;
    }

    private async Task<Result<Unit>> ExecuteAsync(RemoveRoleCommand command, CancellationToken cancellationToken)
    {
        var role = command.Role.Trim();

        if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase))
        {
            if (!command.ActorIsAdmin)
            {
                return Result<Unit>.Failure(
                    ErrorKind.Conflict, "Only admins can remove the Admin role.", ErrorCodes.AdminRoleRestricted);
            }

            if (command.UserId == command.CurrentUserId)
            {
                return Result<Unit>.Failure(
                    ErrorKind.Conflict, "You cannot remove your own Admin role.", ErrorCodes.SelfRoleRemoval);
            }

            var user = await identity.FindByIdAsync(command.UserId);

            if (user is not null
                && user.Roles.Contains(Roles.Admin)
                && await identity.CountActiveAdminsAsync(command.UserId) == 0)
            {
                return Result<Unit>.Failure(
                    ErrorKind.Conflict, "The Admin role cannot be removed from the last active admin.", ErrorCodes.LastAdmin);
            }
        }

        var result = await identity.RemoveFromRoleAsync(command.UserId, role);

        if (!result.IsSuccess)
        {
            return Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code);
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
