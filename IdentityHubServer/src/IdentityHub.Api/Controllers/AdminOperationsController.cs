using IdentityHub.Api.Authentication;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.Operations.Commands;
using IdentityHub.Application.Features.Operations.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly, Roles = Roles.Admin)]
[Route("api/admin")]
public class AdminOperationsController(
    IQueryHandler<GetHealthQuery, HealthReportResponse> getHealth,
    ICommandHandler<StartBackupCommand, BackupResponse> startBackup,
    ICommandHandler<RevokeAllSessionsCommand, Unit> revokeAllSessions) : ControllerBase
{
    [HttpGet("health")]
    public async Task<IActionResult> Health(CancellationToken cancellationToken)
    {
        var result = await getHealth.HandleAsync(new GetHealthQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("backups")]
    [EnableRateLimiting(ServiceCollectionExtensions.BackupPolicy)]
    public async Task<IActionResult> StartBackup(CancellationToken cancellationToken)
    {
        var result = await startBackup.HandleAsync(
            new StartBackupCommand(User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("security/revoke-all-sessions")]
    [EnableRateLimiting(ServiceCollectionExtensions.RevokeAllSessionsPolicy)]
    public async Task<IActionResult> RevokeAllSessions(
        RevokeAllSessionsRequest? request, CancellationToken cancellationToken)
    {
        var result = await revokeAllSessions.HandleAsync(
            new RevokeAllSessionsCommand(
                User.GetUserId(), User.GetSessionId(), request?.KeepCurrentSession ?? true,
                this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
