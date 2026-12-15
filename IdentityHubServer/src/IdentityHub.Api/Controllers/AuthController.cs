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
    ICommandHandler<RegisterCommand, UserDto> register,
    ICommandHandler<LoginCommand, LoginResponse> login,
    ICommandHandler<TwoFactorLoginCommand, AuthResponse> twoFactorLogin,
    ICommandHandler<RefreshTokenCommand, AuthResponse> refreshToken,
    ICommandHandler<LogoutCommand, Unit> logout,
    ICommandHandler<ForgotPasswordCommand, MessageResponse> forgotPassword,
    ICommandHandler<ResetPasswordCommand, MessageResponse> resetPassword,
    ICommandHandler<ChangePasswordCommand, Unit> changePassword,
    IQueryHandler<GetRegistrationRolesQuery, IReadOnlyList<string>> getRegistrationRoles) : ControllerBase
{
    [HttpGet("registration-roles")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.RegisterPolicy)]
    public async Task<IActionResult> RegistrationRoles(CancellationToken cancellationToken)
    {
        var result = await getRegistrationRoles.HandleAsync(new GetRegistrationRolesQuery(), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.RegisterPolicy)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await register.HandleAsync(
            new RegisterCommand(
                request.FullName, request.Email, request.PhoneNumber, request.Password, request.Role,
                this.GetUserAgent(), this.GetIpAddress()),
            cancellationToken);

        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.LoginPolicy)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await login.HandleAsync(
            new LoginCommand(request.Email, request.Password, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("login/two-factor")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.TwoFactorPolicy)]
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
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await forgotPassword.HandleAsync(
            new ForgotPasswordCommand(request.Email, request.Language, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(ServiceCollectionExtensions.PasswordResetPolicy)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        var result = await resetPassword.HandleAsync(
            new ResetPasswordCommand(
                request.Email, request.Token, request.NewPassword, this.GetUserAgent(), this.GetIpAddress()), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }
}
