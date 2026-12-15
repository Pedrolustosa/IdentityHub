using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record ChangePasswordRequest(
    [Required] string CurrentPassword,
    [Required, MinLength(8)] string NewPassword,
    [Required] string ConfirmNewPassword) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!string.Equals(NewPassword, ConfirmNewPassword, StringComparison.Ordinal))
        {
            yield return new ValidationResult("The passwords do not match.", [nameof(ConfirmNewPassword)]);
        }
    }
}
