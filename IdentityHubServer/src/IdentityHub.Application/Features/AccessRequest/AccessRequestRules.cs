using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using Entity = IdentityHub.Domain.Entities.AccessRequest;

namespace IdentityHub.Application.Features.AccessRequest;

internal static class AccessRequestRules
{
    public static DateTime PendingCutoff(DateTime now, int pendingHours) => now.AddHours(-pendingHours);

    public static string? NormalizeNote(string? note) => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    public static bool IsRequestable(RoleDto role) =>
        role.IsRequestable && role.CanBeRequestable && role.MaxGrantHours is >= Entity.MinHours and <= Entity.MaxHours;

    public static string Details(string roleName, int hours) => $"{roleName} ({hours}h)";

    public static AccessRequestDto ToDto(Entity request, DateTime now, int pendingHours, IReadOnlyList<string>? permissions = null)
    {
        return new AccessRequestDto(
            request.Id,
            request.RequesterId,
            request.RequesterEmail,
            request.RoleId,
            request.RoleName,
            request.RequestedHours,
            request.Reason,
            request.GetEffectiveStatus(now, pendingHours),
            AsUtc(request.CreatedAt),
            AsUtc(request.DecidedAt),
            request.DeciderId,
            request.DeciderEmail,
            request.DecisionNote,
            request.GrantedHours,
            AsUtc(request.GrantStartsAt),
            AsUtc(request.GrantExpiresAt),
            AsUtc(request.EndedAt),
            request.IsActive(now),
            request.GetRemainingSeconds(now),
            permissions);
    }

    public static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    public static DateTime? AsUtc(DateTime? value) => value is null ? null : AsUtc(value.Value);

    public static AuditEntry ReviewEntry(
        AuditAction action, string actorUserId, Entity request, int hours, string? ipAddress, string? userAgent)
    {
        return new AuditEntry(
            action, actorUserId, null, request.RequesterId, request.RequesterEmail, ipAddress, userAgent,
            Details(request.RoleName, hours), true);
    }

    public static async Task RecordAsync(
        IAuditService audit,
        AuditAction action,
        string? actorUserId,
        Entity? request,
        string details,
        Result result,
        string? ipAddress,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        await audit.TryRecordAsync(
            new AuditEntry(
                action,
                actorUserId,
                null,
                request?.RequesterId,
                request?.RequesterEmail,
                ipAddress,
                userAgent,
                result.IsSuccess ? details : result.FailureDetails(details),
                result.IsSuccess),
            cancellationToken);
    }

    public static Result<AccessRequestDto> NotFound() =>
        Result<AccessRequestDto>.Failure(ErrorKind.NotFound, "Access request not found.", ErrorCodes.AccessRequestNotFound);

    public static Result<AccessRequestDto> NotPending() =>
        Result<AccessRequestDto>.Failure(ErrorKind.Conflict, "The access request is no longer pending.", ErrorCodes.RequestNotPending);
}
