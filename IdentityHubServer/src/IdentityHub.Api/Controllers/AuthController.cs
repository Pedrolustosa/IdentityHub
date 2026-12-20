using IdentityHub.Api.Authentication;
using IdentityHub.Api.Authorization;
using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;
using IdentityHub.Application.Features.Auth.Query;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    ICommandHandler<RegisterCommand, RegistrationOutcome> register,
    ICommandHandler<LoginCommand, LoginResponse> login,
    ICommandHandler<TwoFactorLoginCommand, AuthResponse> twoFactorLogin,
    ICommandHandler<RefreshTokenCommand, AuthResponse> refreshToken,
    ICommandHandler<LogoutCommand, Unit> logout,
    ICommandHandler<ForgotPasswordCommand, MessageResponse> forgotPassword,
    ICommandHandler<ResetPasswordCommand, MessageResponse> resetPassword,
    ICommandHandler<ChangePasswordCommand, Unit> changePassword,
    ICommandHandler<ConfirmEmailCommand, Unit> confirmEmail,
    ICommandHandler<ResendConfirmationCommand, MessageResponse> resendConfirmation,
    IQueryHandler<GetRegistrationRolesQuery, IReadOnlyList<string>> getRegistrationRoles,
    IQueryHandler<GetRegistrationOptionsQuery, RegistrationOptionsResponse> getRegistrationOptions) : ControllerBase
{
    [HttpGet("registration-roles")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.RegisterPolicy)]
    [EndpointSummary("List the roles that can be chosen at registration")]
    [ProducesResponseType<IReadOnlyList<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RegistrationRoles(CancellationToken cancellationToken)
    {
        var result = await getRegistrationRoles.HandleAsync(new GetRegistrationRolesQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpGet("registration-options")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.RegisterPolicy)]
    [EndpointSummary("Get the registration options")]
    [ProducesResponseType<RegistrationOptionsResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RegistrationOptions(CancellationToken cancellationToken)
    {
        var result = await getRegistrationOptions.HandleAsync(new GetRegistrationOptionsQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.RegisterPolicy)]
    [EndpointSummary("Register an account")]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await register.HandleAsync(
            new RegisterCommand(
                request.FullName, request.Email, request.PhoneNumber, request.Password, request.Role,
                this.GetUserAgent(), this.GetIpAddress(), request.Language),
            cancellationToken);

        if (!result.IsSuccess)
        {
            return this.ToProblem(result);
        }

        return result.Value!.User is { } user
            ? StatusCode(StatusCodes.Status201Created, user)
            : StatusCode(StatusCodes.Status202Accepted, result.Value.Pending);
    }

    [HttpPost("confirm-email")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.ConfirmEmailPolicy)]
    [EndpointSummary("Confirm an email address")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request, CancellationToken cancellationToken)
    {
        var result = await confirmEmail.HandleAsync(
            new ConfirmEmailCommand(request.UserId, request.Token, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpPost("resend-confirmation")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.ResendConfirmationPolicy)]
    [EndpointSummary("Send the email confirmation link again")]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ResendConfirmation(
        ResendConfirmationRequest request, CancellationToken cancellationToken)
    {
        var result = await resendConfirmation.HandleAsync(
            new ResendConfirmationCommand(request.Email, request.Language, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Accepted(result.Value) : this.ToProblem(result);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.LoginPolicy)]
    [EndpointSummary("Sign in with email and password")]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await login.HandleAsync(
            new LoginCommand(request.Email, request.Password, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("login/two-factor")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.TwoFactorPolicy)]
    [EndpointSummary("Complete a sign-in with a two-factor code")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> LoginTwoFactor(TwoFactorLoginRequest request, CancellationToken cancellationToken)
    {
        var result = await twoFactorLogin.HandleAsync(
            new TwoFactorLoginCommand(
                request.ChallengeToken, request.Code, request.RecoveryCode, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("refresh-token")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.RefreshTokenPolicy)]
    [EndpointSummary("Exchange a refresh token for new tokens")]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RefreshToken(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var result = await refreshToken.HandleAsync(
            new RefreshTokenCommand(request.RefreshToken, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("change-password")]
    [Authorize(AuthenticationSchemes = ApiKeyAuthenticationDefaults.JwtOnly)]
    [AllowPasswordChangePending]
    [EnableRateLimiting(ServiceCollectionExtensions.ChangePasswordPolicy)]
    [EndpointSummary("Change the password of the current user")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await changePassword.HandleAsync(
            new ChangePasswordCommand(
                User.GetUserId(), request.CurrentPassword, request.NewPassword, this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpPost("logout")]
    [Authorize]
    [AllowPasswordChangePending]
    [EndpointSummary("End the current session")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken cancellationToken)
    {
        var result = await logout.HandleAsync(
            new LogoutCommand(
                User.GetUserId(), request.RefreshToken, this.GetUserAgent(), this.GetIpAddress(), User.GetSessionId()),
            cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.PasswordResetPolicy)]
    [EndpointSummary("Send a password reset link")]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await forgotPassword.HandleAsync(
            new ForgotPasswordCommand(request.Email, request.Language, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.PasswordResetPolicy)]
    [EndpointSummary("Set a new password with a reset token")]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await resetPassword.HandleAsync(
            new ResetPasswordCommand(
                request.Email, request.Token, request.NewPassword, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
