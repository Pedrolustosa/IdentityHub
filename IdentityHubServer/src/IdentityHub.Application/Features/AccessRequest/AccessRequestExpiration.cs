using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Telemetry;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest;

public static class AccessRequestExpiration
{
    public static async Task CompleteAsync(
        Entity request,
        IPermissionService permissions,
        ISessionInvalidator sessions,
        IAuditService audit,
        ISecurityMetrics metrics,
        CancellationToken cancellationToken)
    {
        metrics.AccessRequestChanged(AccessRequestEvent.Expired);

        if (request.Status == AccessRequestStatus.Approved)
        {
            permissions.InvalidateUser(request.RequesterId);
            sessions.InvalidateUser(request.RequesterId);
        }

        await audit.TryRecordAsync(
            new AuditEntry(
                AuditAction.AccessExpired,
                null,
                null,
                request.RequesterId,
                request.RequesterEmail,
                null,
                null,
                AccessRequestRules.Details(request.RoleName, request.GrantedHours ?? request.RequestedHours),
                true),
            cancellationToken);
    }
}
