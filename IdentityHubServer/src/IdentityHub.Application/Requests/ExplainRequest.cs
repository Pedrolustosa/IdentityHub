using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record ExplainRequest(
    [Required, RegularExpression("^(pt|en)$")] string Language,
    CheckAccessRequest? Check = null,
    SimulateRequest? Simulate = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if ((Check is null) == (Simulate is null))
        {
            yield return new ValidationResult(
                "Send exactly one of check or simulate.", [nameof(Check), nameof(Simulate)]);
        }
    }
}
