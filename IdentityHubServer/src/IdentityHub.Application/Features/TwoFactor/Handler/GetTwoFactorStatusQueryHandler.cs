using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.TwoFactor.Handler;

public class GetTwoFactorStatusQueryHandler(ITwoFactorService twoFactorService)
    : IQueryHandler<GetTwoFactorStatusQuery, TwoFactorStatusResponse>
{
    public async Task<Result<TwoFactorStatusResponse>> HandleAsync(
        GetTwoFactorStatusQuery query, CancellationToken cancellationToken)
    {
        var status = await twoFactorService.GetTwoFactorStatusAsync(query.UserId);
        return Result<TwoFactorStatusResponse>.Success(new TwoFactorStatusResponse(status.Enabled, status.RecoveryCodesLeft));
    }
}
