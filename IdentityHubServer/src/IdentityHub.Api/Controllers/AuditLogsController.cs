using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Audit.Commands;
using IdentityHub.Application.Features.Audit.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/audit-logs")]
public class AuditLogsController(
    IQueryHandler<ListAuditLogsQuery, PagedResponse<AuditLogDto>> listAuditLogs,
    IQueryHandler<ListAuditActionsQuery, IReadOnlyList<string>> listAuditActions,
    IQueryHandler<GetAuditStatusQuery, AuditStatusResponse> getAuditStatus,
    ICommandHandler<VerifyAuditCommand, AuditVerificationResponse> verifyAudit) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.AuditRead)]
    public async Task<IActionResult> List([FromQuery] ListAuditLogsRequest request, CancellationToken cancellationToken)
    {
        var query = new ListAuditLogsQuery(
            request.Search, request.Action, request.Succeeded, request.From, request.To, request.Page, request.PageSize);

        var result = await listAuditLogs.HandleAsync(query, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("status")]
    [HasPermission(Permissions.AuditRead)]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var result = await getAuditStatus.HandleAsync(new GetAuditStatusQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("verify")]
    [HasPermission(Permissions.AuditVerify)]
    [EnableRateLimiting(ServiceCollectionExtensions.AuditVerifyPolicy)]
    public async Task<IActionResult> Verify(CancellationToken cancellationToken)
    {
        var result = await verifyAudit.HandleAsync(
            new VerifyAuditCommand(User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("actions")]
    [HasPermission(Permissions.AuditRead)]
    public async Task<IActionResult> Actions(CancellationToken cancellationToken)
    {
        var result = await listAuditActions.HandleAsync(new ListAuditActionsQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
