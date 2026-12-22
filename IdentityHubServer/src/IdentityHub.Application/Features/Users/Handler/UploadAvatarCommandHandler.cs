using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Application.Features.Users.Handler;

public class UploadAvatarCommandHandler(
    IProfileService profileService,
    IFileStorage storage,
    IAuditService audit,
    TimeProvider timeProvider,
    ILogger<UploadAvatarCommandHandler> logger)
    : ICommandHandler<UploadAvatarCommand, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(UploadAvatarCommand command, CancellationToken cancellationToken)
    {
        var result = await ExecuteAsync(command, cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.AvatarUpdated,
                command.UserId,
                result.Value?.Email,
                command.UserId,
                result.Value?.Email,
                command.IpAddress,
                command.UserAgent,
                result.IsSuccess ? null : result.FailureDetails(),
                result.IsSuccess),
            cancellationToken);

        return result;
    }

    private async Task<Result<UserDto>> ExecuteAsync(UploadAvatarCommand command, CancellationToken cancellationToken)
    {
        if (command.Length > command.MaxBytes)
        {
            return Result<UserDto>.Failure(ErrorKind.Validation, "The image is too large.", ErrorCodes.AvatarTooLarge);
        }

        var header = new byte[AvatarValidator.HeaderLength];
        var read = await command.Content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        var validation = AvatarValidator.Validate(header.AsSpan(0, read), command.Length, command.MaxBytes);

        if (!validation.IsValid)
        {
            return Result<UserDto>.Failure(ErrorKind.Validation, "The image is not valid.", validation.ErrorCode!);
        }

        var previous = await profileService.GetAvatarAsync(command.UserId);
        var fileName = $"{Guid.NewGuid():N}{validation.Extension}";

        try
        {
            await using var buffer = await PrepareAsync(command, header, read, cancellationToken);
            await storage.SaveAsync(fileName, (Stream?)buffer ?? command.Content, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await TryDeleteAsync(fileName, cancellationToken);
            return Result<UserDto>.Failure(ErrorKind.Unavailable, "The image could not be saved.", ErrorCodes.AvatarStorageUnavailable);
        }

        var updated = await profileService.SetAvatarAsync(command.UserId, fileName, timeProvider.GetUtcNow().UtcDateTime);

        if (!updated.IsSuccess)
        {
            await TryDeleteAsync(fileName, cancellationToken);
            return updated;
        }

        if (previous is { } old)
        {
            await TryDeleteAsync(old.FileName, cancellationToken);
        }

        return updated;
    }

    private static async Task<MemoryStream?> PrepareAsync(
        UploadAvatarCommand command, byte[] header, int read, CancellationToken cancellationToken)
    {
        if (command.Content.CanSeek)
        {
            command.Content.Seek(0, SeekOrigin.Begin);
            return null;
        }

        var buffer = new MemoryStream();
        buffer.Write(header, 0, read);
        await command.Content.CopyToAsync(buffer, cancellationToken);

        if (buffer.Length > command.MaxBytes)
        {
            await buffer.DisposeAsync();
            throw new InvalidDataException("The image is too large.");
        }

        buffer.Position = 0;
        return buffer;
    }

    private async Task TryDeleteAsync(string fileName, CancellationToken cancellationToken)
    {
        try
        {
            await storage.DeleteAsync(fileName, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                "AVATAR_FILE_DELETE_FAILED operation={Operation} exception={ExceptionType}",
                "avatar.upload",
                exception.GetType().Name);
        }
    }
}
