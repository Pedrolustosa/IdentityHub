using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface ITwoFactorService
{
    Task<Result> VerifyTwoFactorCodeAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task<Result> VerifyAuthenticatorOrRecoveryAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(string userId);
    Task<AuthenticatorSetupDto?> ResetAuthenticatorAsync(string userId);
    Task<bool> VerifyAuthenticatorCodeAsync(string userId, string code);
    Task<IReadOnlyList<string>?> EnableTwoFactorAsync(string userId);
    Task<bool> DisableTwoFactorAsync(string userId);
    Task<IReadOnlyList<string>?> GenerateRecoveryCodesAsync(string userId);
    Task<bool> RedeemRecoveryCodeAsync(string userId, string code);
}
