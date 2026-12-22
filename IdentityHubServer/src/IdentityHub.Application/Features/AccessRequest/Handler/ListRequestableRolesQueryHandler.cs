using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Query;

namespace IdentityHub.Application.Features.AccessRequest.Handler;

public class ListRequestableRolesQueryHandler(
    IAccessRequestRepository requests,
    IAccountService accountService,
    IRoleService roleService,
    TimeProvider timeProvider) : IQueryHandler<ListRequestableRolesQuery, IReadOnlyList<RequestableRoleDto>>
{
    public async Task<Result<IReadOnlyList<RequestableRoleDto>>> HandleAsync(
        ListRequestableRolesQuery query, CancellationToken cancellationToken)
    {
        var user = await accountService.FindByIdAsync(query.UserId);

        if (user is null)
        {
            return Result<IReadOnlyList<RequestableRoleDto>>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var open = await requests.ListOpenRoleIdsAsync(
            user.Id, now, AccessRequestRules.PendingCutoff(now, query.PendingExpirationHours), cancellationToken);
        var roles = await roleService.ListRolesAsync(cancellationToken);

        IReadOnlyList<RequestableRoleDto> requestable = roles
            .Where(AccessRequestRules.IsRequestable)
            .Where(role => !user.Roles.Any(name => string.Equals(name, role.Name, StringComparison.OrdinalIgnoreCase)))
            .Where(role => !open.Contains(role.Id))
            .Select(role => new RequestableRoleDto(role.Id, role.Name, role.Description, role.MaxGrantHours!.Value, role.Permissions))
            .ToList();

        return Result<IReadOnlyList<RequestableRoleDto>>.Success(requestable);
    }
}
