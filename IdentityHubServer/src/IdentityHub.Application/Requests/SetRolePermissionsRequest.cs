using System.ComponentModel.DataAnnotations;

namespace IdentityHub.Application.Requests;

public record SetRolePermissionsRequest([Required, MaxLength(100)] IReadOnlyList<string> Permissions) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Permissions is null)
        {
            yield break;
        }

        if (Permissions.Any(string.IsNullOrWhiteSpace))
        {
            yield return new ValidationResult("Permissions cannot be empty.", [nameof(Permissions)]);
        }

        if (Permissions.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Permissions.Count)
        {
            yield return new ValidationResult("Permissions must not be repeated.", [nameof(Permissions)]);
        }
    }
}
