using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record AssistantChatRequest(
    [Required, MinLength(1), MaxLength(20)] IReadOnlyList<AssistantMessageRequest> Messages,
    [Required, RegularExpression("^(pt|en)$")] string Language) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Messages is { Count: > 0 } && Messages[^1].Role != "user")
        {
            yield return new ValidationResult("The last message must be from the user.", [nameof(Messages)]);
        }
    }
}
