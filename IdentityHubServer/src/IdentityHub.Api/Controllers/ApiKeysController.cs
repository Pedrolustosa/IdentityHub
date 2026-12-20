using IdentityHub.Api.Authentication;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.ApiKey.Commands;
using IdentityHub.Application.Features.ApiKey.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/api-keys")]
public class ApiKeysController(
    IQueryHandler<ListApiKeysQuery, IReadOnlyList<ApiKeyDto>> listApiKeys,
    ICommandHandler<CreateApiKeyCommand, CreateApiKeyResponse> createApiKey,
    ICommandHandler<RevokeApiKeyCommand, Unit> revokeApiKey) : ControllerBase
{
    [HttpGet]
    [EndpointSummary("List the API keys of the current user")]
    [ProducesResponseType<IReadOnlyList<ApiKeyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken cancellationToken)
    {
        var result = await listApiKeys.HandleAsync(new ListApiKeysQuery(User.GetUserId()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost]
    [EndpointSummary("Create an API key")]
    [ProducesResponseType<CreateApiKeyResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Create(CreateApiKeyRequest request, CancellationToken cancellationToken)
    {
        var command = new CreateApiKeyCommand(
            User.GetUserId(), request.Name, request.Scope, request.ExpiresInDays, this.GetUserAgent(), this.GetIpAddress());

        var result = await createApiKey.HandleAsync(command, cancellationToken);

        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result);
    }

    [HttpDelete("{id:guid}")]
    [EndpointSummary("Revoke an API key")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken cancellationToken)
    {
        var result = await revokeApiKey.HandleAsync(
            new RevokeApiKeyCommand(User.GetUserId(), id, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
