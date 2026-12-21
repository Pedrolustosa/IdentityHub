using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Assistant.Tools;

public class ListAuditEventsTool(IAuditLogRepository auditLogs) : IAssistantTool
{
    public const int MaxLimit = 25;

    public string Permission => Permissions.AuditRead;

    public AiToolDefinition Definition { get; } = ToolJson.Define(
        "list_audit_events",
        "Lists audit events, newest first, optionally filtered by action, result, actor email and period.",
        $$"""{"type":"object","properties":{{{AuditToolFilters.ActionProperty}},{{AuditToolFilters.CommonProperties}},"actorEmail":{"type":"string","maxLength":256,"description":"Exact email of who performed the action."},"limit":{"type":"integer","minimum":1,"maximum":{{MaxLimit}},"description":"Maximum number of events to return. Default 10."} },"additionalProperties":false}""");

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var arguments = new ToolArguments(input, "action", "succeeded", "from", "to", "actorEmail", "limit");
        var filters = AuditToolFilters.Read(arguments);
        var actorEmail = arguments.GetString("actorEmail", 256);
        var limit = arguments.GetInt("limit", 10, 1, MaxLimit);

        var page = await auditLogs.ListAsync(
            null, filters.Action, filters.Succeeded, filters.From, filters.To, 1, limit, cancellationToken, actorEmail);

        return ToolJson.Ok(new
        {
            total = page.TotalCount,
            events = page.Items.Select(log => new
            {
                log.OccurredAt,
                Action = log.Action.ToString(),
                log.Succeeded,
                log.ActorEmail,
                log.TargetEmail,
                log.Details
            })
        });
    }
}
