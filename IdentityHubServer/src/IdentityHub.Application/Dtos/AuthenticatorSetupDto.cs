namespace IdentityHub.Application.Dtos;

public record AuthenticatorSetupDto(string SharedKey, string OtpAuthUri);
