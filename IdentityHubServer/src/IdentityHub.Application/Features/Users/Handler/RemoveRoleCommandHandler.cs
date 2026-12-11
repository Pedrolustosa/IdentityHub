using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Users.Handler;

public class RemoveRoleCommandHandler(IIdentityService identity) : ICommandHandler<RemoveRoleCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RemoveRoleCommand command, CancellationToken cancellationToken)
    {
        if (!Roles.All.Contains(command.Role))
        {
            return Result<Unit>.Failure(ErrorKind.Validation, "Invalid role.");
        }

        if (command.Role == Roles.Admin)
        {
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

        var result = await identity.RemoveFromRoleAsync(command.UserId, command.Role);

        return result.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(result.Kind!.Value, result.Error!, result.Code);
    }
}
