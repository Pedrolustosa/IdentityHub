namespace IdentityHub.Application.Responses;

public record TwoFactorSetupResponse(string SharedKey, string OtpAuthUri);
