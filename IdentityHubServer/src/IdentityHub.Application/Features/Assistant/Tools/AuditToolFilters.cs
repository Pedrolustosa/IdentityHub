using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Assistant.Tools;

public record AuditToolFilters(AuditAction? Action, bool? Succeeded, DateTime? From, DateTime? To)
{
    public static readonly string ActionProperty =
        $$""" "action":{"type":"string","enum":[{{string.Join(",", Enum.GetNames<AuditAction>().Select(name => $"\"{name}\""))}}],"description":"Only events of this action."}""";

    public const string CommonProperties =
        """ "succeeded":{"type":"boolean","description":"true for successful events, false for failures."},"from":{"type":"string","format":"date-time","description":"Start of the period, ISO 8601 UTC, inclusive."},"to":{"type":"string","format":"date-time","description":"End of the period, ISO 8601 UTC, inclusive."}""";

    public static AuditToolFilters Read(ToolArguments arguments)
    {
        var filters = new AuditToolFilters(
            arguments.GetEnum<AuditAction>("action"),
            arguments.GetBool("succeeded"),
            arguments.GetDateTime("from"),
            arguments.GetDateTime("to"));

        if (filters.From > filters.To)
        {
            throw new ToolArgumentException("'from' must be earlier than or equal to 'to'.");
        }

        return filters;
    }
}
