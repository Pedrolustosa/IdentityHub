using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record TwoFactorLoginRequest(
    [Required, MaxLength(2048)] string ChallengeToken,
    [RegularExpression(@"^\d{6}$")] string? Code = null,
    [MaxLength(32)] string? RecoveryCode = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var hasCode = !string.IsNullOrWhiteSpace(Code);
        var hasRecoveryCode = !string.IsNullOrWhiteSpace(RecoveryCode);

        if (hasCode == hasRecoveryCode)
        {
            yield return new ValidationResult(
                "Provide either 'Code' or 'RecoveryCode'.", [nameof(Code), nameof(RecoveryCode)]);
        }
    }
}
