using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class AssignRoleCommandHandler(
    IIdentityService identity,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction,
    IAuditFailureRecorder failures)
    : ICommandHandler<AssignRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(AssignRoleCommand command, CancellationToken cancellationToken)
    {
        var entry = new AuditEntry(
            AuditAction.RoleAssigned, command.CurrentUserId, null, command.UserId, null,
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

    private async Task<Result<Unit>> ExecuteAsync(AssignRoleCommand command, CancellationToken cancellationToken)
    {
        var role = command.Role.Trim();

        if (string.Equals(role, Roles.Admin, StringComparison.OrdinalIgnoreCase) && !command.ActorIsAdmin)
        {
            return Result<Unit>.Failure(
                ErrorKind.Conflict, "Only admins can assign the Admin role.", ErrorCodes.AdminRoleRestricted);
        }

        var result = await identity.AddToRoleAsync(command.UserId, role);

        if (!result.IsSuccess)
        {
            return Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code);
        }

        await versions.IncrementForUserAsync(command.UserId, cancellationToken);

        return Result<Unit>.Success(Unit.Value);
    }
}
