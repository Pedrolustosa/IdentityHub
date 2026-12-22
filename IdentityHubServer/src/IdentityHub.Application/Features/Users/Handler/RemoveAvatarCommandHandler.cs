using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Application.Features.Users.Handler;

public class RemoveAvatarCommandHandler(
    IProfileService profileService,
    IFileStorage storage,
    IAuditService audit,
    ILogger<RemoveAvatarCommandHandler> logger)
    : ICommandHandler<RemoveAvatarCommand, Unit>
{
    public async Task<Result<Unit>> HandleAsync(RemoveAvatarCommand command, CancellationToken cancellationToken)
    {
        var current = await profileService.GetAvatarAsync(command.UserId);

        if (current is not { } avatar)
        {
            return Result<Unit>.Success(Unit.Value);
        }

        var updated = await profileService.SetAvatarAsync(command.UserId, null, null);

        if (updated.IsSuccess)
        {
            try
            {
                await storage.DeleteAsync(avatar.FileName, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(
                    "AVATAR_FILE_DELETE_FAILED operation={Operation} exception={ExceptionType}",
                    "avatar.remove",
                    exception.GetType().Name);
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
            : Result<Unit>.Failure(updated.Kind!.Value, updated.Error!, updated.Code!);
    }
}
