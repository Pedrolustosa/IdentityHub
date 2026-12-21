using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Assistant.Tools;

public class CountAuditEventsTool(IAuditLogRepository auditLogs) : IAssistantTool
{
    public string Permission => Permissions.AuditRead;

    public AiToolDefinition Definition { get; } = ToolJson.Define(
        "count_audit_events",
        "Counts audit events, optionally filtered by action, result and period.",
        $$"""{"type":"object","properties":{{{AuditToolFilters.ActionProperty}},{{AuditToolFilters.CommonProperties}}},"additionalProperties":false}""");

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var arguments = new ToolArguments(input, "action", "succeeded", "from", "to");
        var filters = AuditToolFilters.Read(arguments);

        var page = await auditLogs.ListAsync(
            null, filters.Action, filters.Succeeded, filters.From, filters.To, 1, 1, cancellationToken);

        return ToolJson.Ok(new { count = page.TotalCount });
    }
}
