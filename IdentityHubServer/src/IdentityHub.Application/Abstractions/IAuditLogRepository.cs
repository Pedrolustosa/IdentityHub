using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Abstractions;

public interface IAuditLogRepository
{
    Task<PagedResponse<AuditLogDto>> ListAsync(
        string? search,
        AuditAction? action,
        bool? succeeded,
        DateTime? from,
        DateTime? to,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        string? actorEmail = null);
}
