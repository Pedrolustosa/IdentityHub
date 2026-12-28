using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace IdentityHub.Infrastructure.Services;

public partial class IdentityService
{
    private const int RecoveryCodeCount = 8;

    public Task<Result> VerifyTwoFactorCodeAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default) =>
        VerifySecretAsync(
            userId,
            route,
            ipAddress,
            userAgent,
            AuditAction.TwoFactorVerificationFailed,
            ErrorCodes.InvalidTwoFactorCode,
            "Invalid verification code.",
            async () => await VerifyAuthenticatorCodeAsync(userId, code),
            cancellationToken);

    public Task<Result> VerifyAuthenticatorOrRecoveryAsync(
        string userId, string code, string route, string? ipAddress, string? userAgent, CancellationToken cancellationToken = default)
    {
        var trimmed = code.Trim();
        var isTotp = trimmed.Length == 6 && trimmed.All(char.IsAsciiDigit);

        return VerifySecretAsync(
            userId,
            route,
            ipAddress,
            userAgent,
            AuditAction.TwoFactorVerificationFailed,
            ErrorCodes.InvalidTwoFactorCode,
            "Invalid verification code.",
            async () => isTotp
                ? await VerifyAuthenticatorCodeAsync(userId, trimmed)
                : await RedeemRecoveryCodeAsync(userId, trimmed),
            cancellationToken);
    }

    public async Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null || !user.TwoFactorEnabled)
        {
            return new TwoFactorStatusDto(false, 0);
        }

        return new TwoFactorStatusDto(true, await userManager.CountRecoveryCodesAsync(user));
    }

    public async Task<AuthenticatorSetupDto?> ResetAuthenticatorAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return null;
        }

        await userManager.ResetAuthenticatorKeyAsync(user);
        await ClearTwoFactorLastStepAsync(userId);
        var key = await userManager.GetAuthenticatorKeyAsync(user);

        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        var issuer = Uri.EscapeDataString(twoFactorOptions.Value.Issuer);
        var email = Uri.EscapeDataString(user.Email ?? string.Empty);
        var uri = $"otpauth://totp/{issuer}:{email}?secret={key}&issuer={issuer}&digits=6";

        return new AuthenticatorSetupDto(FormatKey(key), uri);
    }

    public async Task<bool> VerifyAuthenticatorCodeAsync(string userId, string code)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return false;
        }

        var stored = await userManager.GetAuthenticationTokenAsync(
            user, ProtectedUserStore.InternalLoginProvider, ProtectedUserStore.AuthenticatorKeyName);

        if (!totpKeys.TryReveal(stored, out var key))
        {
            await audit.TryRecordAsync(
                new AuditEntry(AuditAction.TotpKeyUnreadable, userId, null, null, null, null, null, null, false),
                CancellationToken.None);
            return false;
        }

        return TotpValidator.FindStep(key, code.Trim(), timeProvider.GetUtcNow()) is { } step
            && await TryConsumeStepAsync(userId, step);
    }

    public async Task<IReadOnlyList<string>?> EnableTwoFactorAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return null;
        }

        var enabled = await userManager.SetTwoFactorEnabledAsync(user, true);

        return enabled.Succeeded ? await GenerateCodesAsync(user) : null;
    }

    public async Task<bool> DisableTwoFactorAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return false;
        }

        var disabled = await userManager.SetTwoFactorEnabledAsync(user, false);

        if (!disabled.Succeeded)
        {
            return false;
        }

        await userManager.ResetAuthenticatorKeyAsync(user);
        await ClearTwoFactorLastStepAsync(userId);
        return true;
    }

    public async Task<IReadOnlyList<string>?> GenerateRecoveryCodesAsync(string userId)
    {
        var user = await userManager.FindByIdAsync(userId);
        return user is null ? null : await GenerateCodesAsync(user);
    }

    public async Task<bool> RedeemRecoveryCodeAsync(string userId, string code)
    {
        var user = await userManager.FindByIdAsync(userId);

        if (user is null || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var redeemed = await userManager.RedeemTwoFactorRecoveryCodeAsync(user, code.Trim());
        return redeemed.Succeeded;
    }

    private async Task<bool> TryConsumeStepAsync(string userId, long step)
    {
        var consumed = await context.Users
            .Where(user => user.Id == userId && (user.TwoFactorLastStep == null || user.TwoFactorLastStep < step))
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.TwoFactorLastStep, step));

        return consumed == 1;
    }

    private Task ClearTwoFactorLastStepAsync(string userId) =>
        context.Users
            .Where(user => user.Id == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.TwoFactorLastStep, (long?)null));

    private async Task<IReadOnlyList<string>?> GenerateCodesAsync(ApplicationUser user)
    {
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        return codes?.ToList();
    }

    private static string FormatKey(string key)
    {
        var normalized = key.ToUpperInvariant();
        return string.Join(" ", normalized.Chunk(4).Select(chunk => new string(chunk)));
    }
}
