using System.ComponentModel.DataAnnotations;
using IdentityHub.Application.Common;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Requests;

public record ListAuditLogsRequest(
    [MaxLength(256)] string? Search = null,
    [EnumDataType(typeof(AuditAction))] AuditAction? Action = null,
    bool? Succeeded = null,
    DateTime? From = null,
    DateTime? To = null,
    [Range(1, Paging.MaxPage)] int Page = 1,
    [Range(1, 100)] int PageSize = 20) : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (From is not null && To is not null && From > To)
        {
            yield return new ValidationResult("'From' must be earlier than or equal to 'To'.", [nameof(From), nameof(To)]);
        }
    }
}
