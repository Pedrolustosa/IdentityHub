using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Operations.Commands;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Operations.Handler;

public class StartBackupCommandHandler(IBackupService backups, IAuditService audit)
    : ICommandHandler<StartBackupCommand, BackupResponse>
{
    public async Task<Result<BackupResponse>> HandleAsync(StartBackupCommand command, CancellationToken cancellationToken)
    {
        var result = await backups.RunAsync(cancellationToken);

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.BackupStarted, command.UserId, null, null, null, command.IpAddress, command.UserAgent,
                result.IsSuccess ? result.Value!.FileName : result.Code, result.IsSuccess),
            cancellationToken);

        return result;
    }
}
