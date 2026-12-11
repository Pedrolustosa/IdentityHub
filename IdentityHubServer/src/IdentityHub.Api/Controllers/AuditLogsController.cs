using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Audit.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[HasPermission(Permissions.AuditRead)]
[Route("api/audit-logs")]
public class AuditLogsController(
    IQueryHandler<ListAuditLogsQuery, PagedResponse<AuditLogDto>> listAuditLogs,
    IQueryHandler<ListAuditActionsQuery, IReadOnlyList<string>> listAuditActions) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] ListAuditLogsRequest request, CancellationToken cancellationToken)
    {
        var query = new ListAuditLogsQuery(
            request.Search, request.Action, request.Succeeded, request.From, request.To, request.Page, request.PageSize);

        var result = await listAuditLogs.HandleAsync(query, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("actions")]
    public async Task<IActionResult> Actions(CancellationToken cancellationToken)
    {
        var result = await listAuditActions.HandleAsync(new ListAuditActionsQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
