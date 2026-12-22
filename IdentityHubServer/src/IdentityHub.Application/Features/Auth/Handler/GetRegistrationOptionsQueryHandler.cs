using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Auth.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Auth.Handler;

public class GetRegistrationOptionsQueryHandler(IRegistrationPolicy policy)
    : IQueryHandler<GetRegistrationOptionsQuery, RegistrationOptionsResponse>
{
    public Task<Result<RegistrationOptionsResponse>> HandleAsync(
        GetRegistrationOptionsQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(Result<RegistrationOptionsResponse>.Success(
            new RegistrationOptionsResponse(
                policy.SelfAssignableRoles, policy.RequireEmailConfirmation, policy.PublicEnabled)));
}
