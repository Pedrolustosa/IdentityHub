using IdentityHub.Application.Dtos;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Entities;

namespace IdentityHub.Application.Abstractions;

public interface IAccessRequestRepository
{
    Task<AccessRequestOpening> TryOpenAsync(AccessRequest request, DateTime now, DateTime pendingCutoff, CancellationToken cancellationToken);
    Task<AccessRequest?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<AccessRequest>> ListByRequesterAsync(string requesterId, CancellationToken cancellationToken);
    Task<PagedResponse<AccessRequest>> ListAsync(
        string? status, string? search, string? roleId, DateTime now, DateTime pendingCutoff, int page, int pageSize,
        CancellationToken cancellationToken);
    Task<int> CountPendingAsync(DateTime pendingCutoff, CancellationToken cancellationToken);
    Task<int> CountPendingByRequesterAsync(string requesterId, DateTime pendingCutoff, CancellationToken cancellationToken);
    Task<bool> HasOpenAsync(string requesterId, string roleId, DateTime now, DateTime pendingCutoff, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> ListOpenRoleIdsAsync(string requesterId, DateTime now, DateTime pendingCutoff, CancellationToken cancellationToken);
    Task<IReadOnlyList<AccessRequest>> ListExpirableAsync(DateTime now, DateTime pendingCutoff, int take, CancellationToken cancellationToken);
    Task<bool> TryExpireAsync(AccessRequest request, DateTime now, CancellationToken cancellationToken);
    Task<bool> TrySaveChangesAsync(CancellationToken cancellationToken);
}
