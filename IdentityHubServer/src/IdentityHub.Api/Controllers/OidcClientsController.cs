using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Oidc.Commands;
using IdentityHub.Application.Features.Oidc.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/oidc/clients")]
public class OidcClientsController(
    IQueryHandler<ListClientsQuery, IReadOnlyList<OidcClientDto>> listClients,
    IQueryHandler<GetClientQuery, OidcClientDetailResponse> getClient,
    ICommandHandler<CreateClientCommand, OidcClientSecretResponse> createClient,
    ICommandHandler<UpdateClientCommand, OidcClientDto> updateClient,
    ICommandHandler<RotateClientSecretCommand, OidcClientSecretResponse> rotateSecret,
    ICommandHandler<DeleteClientCommand, Unit> deleteClient) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.OidcClientsRead)]
    [EndpointSummary("List OIDC client applications")]
    [ProducesResponseType<IReadOnlyList<OidcClientDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var result = await listClients.HandleAsync(new ListClientsQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("{id}")]
    [HasPermission(Permissions.OidcClientsRead)]
    [EndpointSummary("Get an OIDC client application")]
    [ProducesResponseType<OidcClientDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(string id, CancellationToken cancellationToken)
    {
        var result = await getClient.HandleAsync(new GetClientQuery(id), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost]
    [HasPermission(Permissions.OidcClientsManage)]
    [EndpointSummary("Register an OIDC client application")]
    [ProducesResponseType<OidcClientSecretResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Create(CreateOidcClientRequest request, CancellationToken cancellationToken)
    {
        var result = await createClient.HandleAsync(
            new CreateClientCommand(
                request.ClientId,
                request.DisplayName,
                request.Type,
                request.ConsentType,
                request.RedirectUris,
                request.PostLogoutRedirectUris,
                request.AllowedScopes,
                User.GetUserId(),
                this.GetUserAgent(),
                this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value!.Client.Id }, result.Value)
            : this.ToProblem(result);
    }

    [HttpPut("{id}")]
    [HasPermission(Permissions.OidcClientsManage)]
    [EndpointSummary("Update an OIDC client application")]
    [ProducesResponseType<OidcClientDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Update(string id, UpdateOidcClientRequest request, CancellationToken cancellationToken)
    {
        var result = await updateClient.HandleAsync(
            new UpdateClientCommand(
                id,
                request.DisplayName,
                request.ConsentType,
                request.RedirectUris,
                request.PostLogoutRedirectUris,
                request.AllowedScopes,
                User.GetUserId(),
                this.GetUserAgent(),
                this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("{id}/rotate-secret")]
    [HasPermission(Permissions.OidcClientsManage)]
    [EndpointSummary("Generate a new client secret")]
    [ProducesResponseType<OidcClientSecretResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RotateSecret(string id, CancellationToken cancellationToken)
    {
        var result = await rotateSecret.HandleAsync(
            new RotateClientSecretCommand(id, User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpDelete("{id}")]
    [HasPermission(Permissions.OidcClientsManage)]
    [EndpointSummary("Delete an OIDC client application")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Delete(string id, CancellationToken cancellationToken)
    {
        var result = await deleteClient.HandleAsync(
            new DeleteClientCommand(id, User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
