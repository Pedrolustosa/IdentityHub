using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Api.Controllers;

[ApiController]
[HasPermission(Permissions.AccessSimulate, AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/access")]
public class AccessController(
    IQueryHandler<GetEffectiveAccessQuery, EffectiveAccessResponse> effective,
    IQueryHandler<CheckAccessQuery, CheckAccessResponse> check,
    IQueryHandler<ListPermissionHoldersQuery, PagedResponse<PermissionHolderDto>> holders,
    IQueryHandler<SimulateAccessQuery, SimulationResponse> simulate,
    IQueryHandler<ExplainAccessQuery, ExplainResponse> explain) : ControllerBase
{
    [HttpGet("users/{userId}/effective")]
    public async Task<IActionResult> Effective(string userId, CancellationToken cancellationToken)
    {
        var result = await effective.HandleAsync(new GetEffectiveAccessQuery(userId), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("check")]
    public async Task<IActionResult> Check(CheckAccessRequest request, CancellationToken cancellationToken)
    {
        var result = await check.HandleAsync(ToQuery(request), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("permissions/{permission}/holders")]
    public async Task<IActionResult> Holders(
        string permission, [FromQuery] ListPermissionHoldersRequest request, CancellationToken cancellationToken)
    {
        var result = await holders.HandleAsync(
            new ListPermissionHoldersQuery(permission, request.Page, request.PageSize), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("simulate")]
    [RequestSizeLimit(65536)]
    public async Task<IActionResult> Simulate(SimulateRequest request, CancellationToken cancellationToken)
    {
        var result = await simulate.HandleAsync(ToQuery(request), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("explain")]
    [RequestSizeLimit(65536)]
    [EnableRateLimiting(ServiceCollectionExtensions.AssistantPolicy)]
    public async Task<IActionResult> Explain(ExplainRequest request, CancellationToken cancellationToken)
    {
        var query = new ExplainAccessQuery(
            request.Language,
            request.Check is null ? null : ToQuery(request.Check),
            request.Simulate is null ? null : ToQuery(request.Simulate));

        var result = await explain.HandleAsync(query, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    private static CheckAccessQuery ToQuery(CheckAccessRequest request)
    {
        return new CheckAccessQuery(request.UserId.Trim(), request.Permission.Trim());
    }

    private SimulateAccessQuery ToQuery(SimulateRequest request)
    {
        return new SimulateAccessQuery(
            request.Changes.Select(change => change.ToChange()).ToList(), User.GetUserId(), User.IsAdmin());
    }
}
