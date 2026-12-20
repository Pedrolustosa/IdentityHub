using IdentityHub.Api.Authentication;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Features.TwoFactor.Commands;
using IdentityHub.Application.Features.TwoFactor.Query;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
[Route("api/two-factor")]
public class TwoFactorController(
    IQueryHandler<GetTwoFactorStatusQuery, TwoFactorStatusResponse> getStatus,
    ICommandHandler<SetupTwoFactorCommand, TwoFactorSetupResponse> setup,
    ICommandHandler<EnableTwoFactorCommand, RecoveryCodesResponse> enable,
    ICommandHandler<DisableTwoFactorCommand, Unit> disable,
    ICommandHandler<RegenerateRecoveryCodesCommand, RecoveryCodesResponse> regenerateRecoveryCodes) : ControllerBase
{
    [HttpGet("status")]
    [EndpointSummary("Get the two-factor status")]
    [ProducesResponseType<TwoFactorStatusResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var result = await getStatus.HandleAsync(new GetTwoFactorStatusQuery(User.GetUserId()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("setup")]
    [EndpointSummary("Start the two-factor setup")]
    [ProducesResponseType<TwoFactorSetupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Setup(CancellationToken cancellationToken)
    {
        var result = await setup.HandleAsync(
            new SetupTwoFactorCommand(User.GetUserId(), this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("enable")]
    [EnableRateLimiting(ServiceCollectionExtensions.TwoFactorPolicy)]
    [EndpointSummary("Enable two-factor authentication")]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Enable(EnableTwoFactorRequest request, CancellationToken cancellationToken)
    {
        var result = await enable.HandleAsync(
            new EnableTwoFactorCommand(
                User.GetUserId(), User.GetSessionId(), request.Code, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("disable")]
    [EnableRateLimiting(ServiceCollectionExtensions.ChangePasswordPolicy)]
    [EndpointSummary("Disable two-factor authentication")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Disable(DisableTwoFactorRequest request, CancellationToken cancellationToken)
    {
        var result = await disable.HandleAsync(
            new DisableTwoFactorCommand(
                User.GetUserId(), User.GetSessionId(), request.Password, request.Code,
                this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpPost("recovery-codes")]
    [EnableRateLimiting(ServiceCollectionExtensions.TwoFactorPolicy)]
    [EndpointSummary("Generate new recovery codes")]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RegenerateRecoveryCodes(
        RegenerateRecoveryCodesRequest request, CancellationToken cancellationToken)
    {
        var result = await regenerateRecoveryCodes.HandleAsync(
            new RegenerateRecoveryCodesCommand(
                User.GetUserId(), User.GetSessionId(), request.Code, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
