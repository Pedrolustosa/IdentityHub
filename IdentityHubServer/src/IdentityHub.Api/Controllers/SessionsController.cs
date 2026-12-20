using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Session.Commands;
using IdentityHub.Application.Features.Session.Query;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/sessions")]
public class SessionsController(
    IQueryHandler<ListSessionsQuery, IReadOnlyList<SessionDto>> listSessions,
    ICommandHandler<RevokeSessionCommand, Unit> revokeSession,
    ICommandHandler<RevokeOtherSessionsCommand, Unit> revokeOtherSessions) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("List the sessions of the current user")]
    [ProducesResponseType<IReadOnlyList<SessionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await listSessions.HandleAsync(
            new ListSessionsQuery(User.GetUserId(), User.GetSessionId()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpDelete("others")]
    [EndpointSummary("End every other session of the current user")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RevokeOthers(CancellationToken cancellationToken)
    {
        var result = await revokeOtherSessions.HandleAsync(
            new RevokeOtherSessionsCommand(User.GetUserId(), User.GetSessionId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpDelete("{sessionId:guid}")]
    [EndpointSummary("End one session of the current user")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Revoke(Guid sessionId, CancellationToken cancellationToken)
    {
        var result = await revokeSession.HandleAsync(
            new RevokeSessionCommand(User.GetUserId(), sessionId, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
