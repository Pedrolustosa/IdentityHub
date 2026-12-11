using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class RemoveAvatarCommandHandler(
    IIdentityService identity,
    IFileStorage storage,
    IAuditService audit)
    : ICommandHandler<RemoveAvatarCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RemoveAvatarCommand command, CancellationToken cancellationToken)
    {
        var current = await identity.GetAvatarAsync(command.UserId);

        if (current is not { } avatar)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        var updated = await identity.SetAvatarAsync(command.UserId, null, null);

        if (updated.IsSuccess)
        {
            try
            {
                await storage.DeleteAsync(avatar.FileName, cancellationToken);
            }
            catch (Exception)
            {
            }
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.AvatarRemoved,
                command.UserId,
                updated.Value?.Email,
                command.UserId,
                updated.Value?.Email,
                command.IpAddress,
                command.UserAgent,
                updated.IsSuccess ? null : updated.FailureDetails(),
                updated.IsSuccess),
            cancellationToken);

        return updated.IsSuccess
            ? Result<Unit>.Success(Unit.Value)
            : Result<Unit>.Failure(updated.Kind!.Value, updated.Error!, updated.Code);
    }
}
