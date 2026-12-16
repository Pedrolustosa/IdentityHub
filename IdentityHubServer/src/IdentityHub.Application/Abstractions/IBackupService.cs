using IdentityHub.Application.Common;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Abstractions;

public interface IBackupService
{
    Task<Result<BackupResponse>> RunAsync(CancellationToken cancellationToken);
}
