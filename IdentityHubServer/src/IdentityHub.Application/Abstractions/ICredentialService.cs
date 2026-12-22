using IdentityHub.Application.Common;

namespace IdentityHub.Application.Abstractions;

public interface ICredentialService
{
    Task<bool> CheckPasswordAsync(string userId, string password);
    void VerifyDecoyPassword(string password);
    void HashDecoyPassword(string password);
    Task<Result> ValidatePasswordAsync(string password);
    Task<Result> VerifyCurrentPasswordAsync(
        string userId, string password, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default);
    Task<Result> ChangePasswordAsync(string userId, string currentPassword, string newPassword);
    Task<string?> GeneratePasswordResetTokenAsync(string userId);
    Task<Result> ResetPasswordAsync(string userId, string token, string newPassword);
    Task<bool> IsLockedOutAsync(string userId);
}
