using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Assistant.Tools;

public class CountUsersTool(IAccountService accountService) : IAssistantTool
{
    public string Permission => Permissions.UsersRead;

    public AiToolDefinition Definition { get; } = ToolJson.Define(
        "count_users",
        "Counts registered users, optionally filtered by role and by active status.",
        $$"""{"type":"object","properties":{{{UserToolFilters.RoleProperty}},{{UserToolFilters.IsActiveProperty}}},"additionalProperties":false}""");

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var arguments = new ToolArguments(input, "role", "isActive");
        var role = UserToolFilters.GetRole(arguments);
        var isActive = arguments.GetBool("isActive");

        var page = await accountService.ListUsersAsync(null, role, isActive, 1, 1, cancellationToken);

        return ToolJson.Ok(new { count = page.TotalCount });
    }
}
