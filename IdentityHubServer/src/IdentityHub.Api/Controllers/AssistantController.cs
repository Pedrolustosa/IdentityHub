using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Features.Assistant.Commands;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Api.Controllers;

[ApiController]
[HasPermission(Permissions.AssistantUse)]
[Route("api/assistant")]
public class AssistantController(
    ICommandHandler<AssistantChatCommand, AssistantChatResponse> chat) : ControllerBase
{
    [HttpPost("chat")]
    [RequestSizeLimit(65536)]
    [EnableRateLimiting(ServiceCollectionExtensions.AssistantPolicy)]
    [EndpointSummary("Ask the AI assistant")]
    [ProducesResponseType<AssistantChatResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Chat(AssistantChatRequest request, CancellationToken cancellationToken)
    {
        var command = new AssistantChatCommand(
            request.Messages, request.Language, User.GetUserId(), User.GetRoles(), this.GetUserAgent(),
            this.GetIpAddress());

        var result = await chat.HandleAsync(command, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
