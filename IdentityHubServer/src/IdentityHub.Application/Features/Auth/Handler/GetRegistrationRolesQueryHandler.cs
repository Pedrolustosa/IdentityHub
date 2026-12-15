using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Query;

namespace IdentityHub.Application.Features.Auth.Handler;

public class GetRegistrationRolesQueryHandler(IRegistrationPolicy policy)
    : IQueryHandler<GetRegistrationRolesQuery, IReadOnlyList<string>>
{
    public Task<Result<IReadOnlyList<string>>> HandleAsync(
        GetRegistrationRolesQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<string>>.Success(policy.SelfAssignableRoles));
}
