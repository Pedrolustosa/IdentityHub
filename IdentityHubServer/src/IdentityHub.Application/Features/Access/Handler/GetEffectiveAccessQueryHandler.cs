using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Access.Handler;

public class GetEffectiveAccessQueryHandler(IAccessSnapshotReader reader)
    : IQueryHandler<GetEffectiveAccessQuery, EffectiveAccessResponse>
{
    public async Task<Result<EffectiveAccessResponse>> HandleAsync(
        GetEffectiveAccessQuery query, CancellationToken cancellationToken)
    {
        var user = await reader.FindUserAsync(query.UserId, cancellationToken);

        if (user is null)
        {
            return Result<EffectiveAccessResponse>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        var snapshot = new AccessSnapshot(await reader.LoadRolesAsync(cancellationToken), [user]);
        var current = snapshot.FindUser(user.Id)!;
        var permissions = AccessEvaluator.Effective(snapshot, current)
            .Select(item => new EffectivePermissionDto(
                item.Permission,
                item.Sources,
                item.Implicit,
                item.TemporarySources.Select(grant => new TemporaryGrantDto(grant.Role, grant.ExpiresAt)).ToList()))
            .ToList();

        return Result<EffectiveAccessResponse>.Success(new EffectiveAccessResponse(
            current.Id,
            current.FullName,
            current.Email,
            current.IsActive,
            AccessEvaluator.IsAdmin(current),
            AccessEvaluator.OrderedRoles(current),
            permissions,
            AccessEvaluator.OrderedGrants(current).Select(grant => new TemporaryGrantDto(grant.Role, grant.ExpiresAt)).ToList()));
    }
}
