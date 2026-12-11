namespace IdentityHub.Application.Dtos;

public record TwoFactorStatusDto(bool Enabled, int RecoveryCodesLeft);
