using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Role.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Role.Handler;

public class CreateRoleCommandHandler(IIdentityService identity, IAuditService audit)
    : ICommandHandler<CreateRoleCommand, RoleDto>
{
    public async Task<Result<RoleDto>> HandleAsync(CreateRoleCommand command, CancellationToken cancellationToken)
    {
        var name = command.Name.Trim();
        var result = await ExecuteAsync(name, command.Description, cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.RoleCreated, command.ActorUserId, null, null, null, command.IpAddress, command.UserAgent,
                result.IsSuccess ? name : result.FailureDetails(name), result.IsSuccess),
            cancellationToken);

        return result;
    }

    private async Task<Result<RoleDto>> ExecuteAsync(string name, string? description, CancellationToken cancellationToken)
    {
        if (await identity.RoleNameExistsAsync(name, null, cancellationToken))
        {
            return Result<RoleDto>.Failure(ErrorKind.Conflict, "A role with this name already exists.", ErrorCodes.RoleNameInUse);
        }

        return await identity.CreateRoleAsync(name, RoleRules.NormalizeDescription(description), cancellationToken);
    }
}
