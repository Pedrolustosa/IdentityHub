using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Access.Handler;

public class CheckAccessQueryHandler(AccessInspector inspector) : IQueryHandler<CheckAccessQuery, CheckAccessResponse>
{
    public async Task<Result<CheckAccessResponse>> HandleAsync(CheckAccessQuery query, CancellationToken cancellationToken)
    {
        var outcome = await inspector.CheckAsync(query.UserId, query.Permission, cancellationToken);

        if (!outcome.IsSuccess)
        {
            return Result<CheckAccessResponse>.Failure(outcome.Kind!.Value, outcome.Error!, outcome.Code!);
        }

        var result = outcome.Value!.Result;

        return Result<CheckAccessResponse>.Success(new CheckAccessResponse(
            result.Allowed,
            result.Decision,
            result.Trace.Select(step => new AccessTraceStepDto(step.Role, step.Grants, step.Temporary, step.ExpiresAt)).ToList(),
            result.GrantableBy));
    }
}
