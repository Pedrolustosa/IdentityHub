using IdentityHub.Api.Extensions;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Requests;
using IdentityHub.Application.Responses;
using IdentityHub.Application.Features.Auth.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IdentityHub.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    ICommandHandler<RegisterCommand, UserDto> register,
    ICommandHandler<LoginCommand, AuthResponse> login,
    ICommandHandler<RefreshTokenCommand, AuthResponse> refreshToken,
    ICommandHandler<LogoutCommand, Unit> logout) : ControllerBase
{
    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var result = await register.HandleAsync(
            new RegisterCommand(request.FullName, request.Email, request.PhoneNumber, request.Password, request.Role),
            cancellationToken);

        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : this.ToProblem(result);
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await login.HandleAsync(new LoginCommand(request.Email, request.Password), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("refresh-token")]
    [AllowAnonymous]
    public async Task<IActionResult> RefreshToken(RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var result = await refreshToken.HandleAsync(new RefreshTokenCommand(request.RefreshToken), cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : this.ToProblem(result);
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken cancellationToken)
    {
        var result = await logout.HandleAsync(new LogoutCommand(User.GetUserId(), request.RefreshToken), cancellationToken);

        return result.IsSuccess ? NoContent() : this.ToProblem(result);
    }
}
