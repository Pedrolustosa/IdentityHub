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

        var result = await identity.RemoveFromRoleAsync(command.UserId, command.Role);

        return result.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(result.Kind!.Value, result.Error!);
    }
}
