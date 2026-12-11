namespace IdentityHub.Application.Responses;

public record TwoFactorStatusResponse(bool Enabled, int RecoveryCodesLeft);
