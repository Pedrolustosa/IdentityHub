using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Audit.Commands;
using IdentityHub.Application.Features.Audit.Query;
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
[Authorize]
[Route("api/audit-logs")]
public class AuditLogsController(
    IQueryHandler<ListAuditLogsQuery, PagedResponse<AuditLogDto>> listAuditLogs,
    IQueryHandler<ListAuditActionsQuery, IReadOnlyList<string>> listAuditActions,
    IQueryHandler<GetAuditStatusQuery, AuditStatusResponse> getAuditStatus,
    ICommandHandler<VerifyAuditCommand, AuditVerificationResponse> verifyAudit,
    IOptions<AuditSettings> settings) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.AuditRead)]
    [EndpointSummary("List audit log entries")]
    [EndpointDescription(
        "A search without from only looks at the Audit:SearchDefaultWindowDays days (30 by default) "
        + "before to, or before now when to is absent. Send from to search older entries.")]
    [ProducesResponseType<PagedResponse<AuditLogDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListAuditLogsRequest request, CancellationToken cancellationToken)
    {
        var query = new ListAuditLogsQuery(
            request.Search, request.Action, request.Succeeded, request.From, request.To, request.Page, request.PageSize,
            settings.Value.SearchDefaultWindowDays);

        var result = await listAuditLogs.HandleAsync(query, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("status")]
    [HasPermission(Permissions.AuditRead)]
    [EndpointSummary("Get the audit integrity status")]
    [ProducesResponseType<AuditStatusResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var result = await getAuditStatus.HandleAsync(new GetAuditStatusQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("verify")]
    [HasPermission(Permissions.AuditVerify)]
    [EnableRateLimiting(ServiceCollectionExtensions.AuditVerifyPolicy)]
    [EndpointSummary("Verify the audit hash chain now")]
    [ProducesResponseType<AuditVerificationResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Verify(CancellationToken cancellationToken)
    {
        var result = await verifyAudit.HandleAsync(
            new VerifyAuditCommand(User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("actions")]
    [HasPermission(Permissions.AuditRead)]
    [EndpointSummary("List the audit action names")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Actions(CancellationToken cancellationToken)
    {
        var result = await listAuditActions.HandleAsync(new ListAuditActionsQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
