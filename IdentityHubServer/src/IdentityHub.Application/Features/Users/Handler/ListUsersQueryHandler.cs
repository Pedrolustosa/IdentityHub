using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Users.Handler;

public class ListUsersQueryHandler(IAccountService accountService, IRoleService roleService)
    : IQueryHandler<ListUsersQuery, PagedResponse<UserListItemDto>>
{
    public async Task<Result<PagedResponse<UserListItemDto>>> HandleAsync(
        ListUsersQuery query, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(query.Role)
            && !await roleService.RoleNameExistsAsync(query.Role, null, cancellationToken))
        {
            return Result<PagedResponse<UserListItemDto>>.Failure(
                ErrorKind.Validation, "Unknown role.", ErrorCodes.InvalidRole);
        }

        var page = await accountService.ListUsersAsync(
            query.Search, query.Role, query.IsActive, query.Page, query.PageSize, cancellationToken);

        return Result<PagedResponse<UserListItemDto>>.Success(page);
    }
}
