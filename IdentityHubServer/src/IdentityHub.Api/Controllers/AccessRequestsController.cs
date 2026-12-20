using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Application.Features.AccessRequest.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/access-requests")]
public class AccessRequestsController(
    IQueryHandler<ListRequestableRolesQuery, IReadOnlyList<RequestableRoleDto>> listRequestableRoles,
    IQueryHandler<ListMyAccessRequestsQuery, IReadOnlyList<AccessRequestDto>> listMine,
    IQueryHandler<ListAccessRequestsQuery, PagedResponse<AccessRequestDto>> listAll,
    IQueryHandler<GetPendingCountQuery, PendingCountResponse> getPendingCount,
    ICommandHandler<CreateAccessRequestCommand, AccessRequestDto> create,
    ICommandHandler<CancelAccessRequestCommand, AccessRequestDto> cancel,
    ICommandHandler<ApproveAccessRequestCommand, AccessRequestDto> approve,
    ICommandHandler<DenyAccessRequestCommand, AccessRequestDto> deny,
    ICommandHandler<RevokeAccessGrantCommand, AccessRequestDto> revoke,
    IOptions<AccessRequestSettings> settings) : ControllerBase
{
    private int PendingHours => Math.Max(settings.Value.PendingExpirationHours, 1);

    [HttpGet("requestable-roles")]
    [EndpointSummary("List the roles the current user can request")]
    [ProducesResponseType<IReadOnlyList<RequestableRoleDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RequestableRoles(CancellationToken cancellationToken)
    {
        var result = await listRequestableRoles.HandleAsync(
            new ListRequestableRolesQuery(User.GetUserId(), PendingHours), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost]
    [EnableRateLimiting(ServiceCollectionExtensions.AccessRequestsPolicy)]
    [EndpointSummary("Request temporary access to a role")]
    [ProducesResponseType<AccessRequestDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateAccessRequestRequest request, CancellationToken cancellationToken)
    {
        var result = await create.HandleAsync(
            new CreateAccessRequestCommand(
                User.GetUserId(),
                request.RoleId,
                request.Hours,
                request.Reason,
                Math.Max(settings.Value.MaxPendingPerUser, 1),
                PendingHours,
                this.GetUserAgent(),
                this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result);
    }

    [HttpGet("mine")]
    [EndpointSummary("List the access requests of the current user")]
    [ProducesResponseType<IReadOnlyList<AccessRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken)
    {
        var result = await listMine.HandleAsync(new ListMyAccessRequestsQuery(User.GetUserId(), PendingHours), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id:guid}/cancel")]
    [EnableRateLimiting(ServiceCollectionExtensions.AccessRequestsPolicy)]
    [EndpointSummary("Cancel a pending access request")]
    [ProducesResponseType<AccessRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var result = await cancel.HandleAsync(
            new CancelAccessRequestCommand(id, User.GetUserId(), PendingHours, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet]
    [HasPermission(Permissions.AccessReview)]
    [EndpointSummary("List access requests for review")]
    [ProducesResponseType<PagedResponse<AccessRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListAccessRequestsRequest request, CancellationToken cancellationToken)
    {
        var result = await listAll.HandleAsync(
            new ListAccessRequestsQuery(request.Status, request.Search, request.RoleId, request.Page, request.PageSize, PendingHours),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("pending-count")]
    [HasPermission(Permissions.AccessReview)]
    [EndpointSummary("Count the access requests waiting for review")]
    [ProducesResponseType<PendingCountResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PendingCount(CancellationToken cancellationToken)
    {
        var result = await getPendingCount.HandleAsync(new GetPendingCountQuery(PendingHours), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id:guid}/approve")]
    [HasPermission(Permissions.AccessReview)]
    [EnableRateLimiting(ServiceCollectionExtensions.AccessRequestsPolicy)]
    [EndpointSummary("Approve an access request")]
    [ProducesResponseType<AccessRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Approve(Guid id, ApproveAccessRequestRequest request, CancellationToken cancellationToken)
    {
        var result = await approve.HandleAsync(
            new ApproveAccessRequestCommand(
                id,
                request.Hours,
                request.Note,
                User.GetUserId(),
                User.GetRoles(),
                PendingHours,
                this.GetUserAgent(),
                this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id:guid}/deny")]
    [HasPermission(Permissions.AccessReview)]
    [EnableRateLimiting(ServiceCollectionExtensions.AccessRequestsPolicy)]
    [EndpointSummary("Deny an access request")]
    [ProducesResponseType<AccessRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Deny(Guid id, DenyAccessRequestRequest request, CancellationToken cancellationToken)
    {
        var result = await deny.HandleAsync(
            new DenyAccessRequestCommand(id, request.Note, User.GetUserId(), PendingHours, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id:guid}/revoke")]
    [HasPermission(Permissions.AccessReview)]
    [EnableRateLimiting(ServiceCollectionExtensions.AccessRequestsPolicy)]
    [EndpointSummary("Revoke an active temporary grant")]
    [ProducesResponseType<AccessRequestDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Revoke(Guid id, RevokeAccessGrantRequest request, CancellationToken cancellationToken)
    {
        var result = await revoke.HandleAsync(
            new RevokeAccessGrantCommand(id, request.Note, User.GetUserId(), PendingHours, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
