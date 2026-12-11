using System.ComponentModel.DataAnnotations;
using IdentityHub.Application.Common.Access;

namespace IdentityHub.Application.Requests;

public record ScenarioChangeRequest(
    [Required, MaxLength(32)] string Type,
    [MaxLength(450)] string? UserId = null,
    [MaxLength(256)] string? RoleName = null,
    [MaxLength(100)] string? Permission = null) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!ScenarioChangeTypes.IsKnown(Type))
        {
            yield return new ValidationResult("Unknown change type.", [nameof(Type)]);
            yield break;
        }

        if (ScenarioChangeTypes.RequiresUser(Type) && string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationResult("A user is required for this change.", [nameof(UserId)]);
        }

        if (ScenarioChangeTypes.RequiresRole(Type) && string.IsNullOrWhiteSpace(RoleName))
        {
            yield return new ValidationResult("A role is required for this change.", [nameof(RoleName)]);
        }

        if (ScenarioChangeTypes.RequiresPermission(Type) && string.IsNullOrWhiteSpace(Permission))
        {
            yield return new ValidationResult("A permission is required for this change.", [nameof(Permission)]);
        }
    }

    public ScenarioChange ToChange()
    {
        return new ScenarioChange(Type, UserId?.Trim(), RoleName?.Trim(), Permission?.Trim());
    }
}
