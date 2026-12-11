using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Role.Query;

namespace IdentityHub.Application.Features.Role.Handler;

public class GetRolesQueryHandler(IIdentityService identity) : IQueryHandler<GetRolesQuery, IReadOnlyList<string>>
{
    public async Task<Result<IReadOnlyList<string>>> HandleAsync(GetRolesQuery query, CancellationToken cancellationToken)
    {
        var roles = await identity.GetRolesAsync();
        return Result<IReadOnlyList<string>>.Success(roles);
    }
}
