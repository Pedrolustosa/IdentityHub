using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Assistant.Tools;

public class SearchUsersTool(IAccountService accountService) : IAssistantTool
{
    public const int MaxLimit = 20;

    public string Permission => Permissions.UsersRead;

    public AiToolDefinition Definition { get; } = ToolJson.Define(
        "search_users",
        "Searches users by part of the name or email, optionally filtered by role and active status. Returns name, email, roles and active status.",
        $$"""{"type":"object","properties":{"query":{"type":"string","maxLength":100,"description":"Part of the full name or email."},{{UserToolFilters.RoleProperty}},{{UserToolFilters.IsActiveProperty}},"limit":{"type":"integer","minimum":1,"maximum":{{MaxLimit}},"description":"Maximum number of users to return. Default 10."} },"additionalProperties":false}""");

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var arguments = new ToolArguments(input, "query", "role", "isActive", "limit");
        var query = arguments.GetString("query", 100);
        var role = UserToolFilters.GetRole(arguments);
        var isActive = arguments.GetBool("isActive");
        var limit = arguments.GetInt("limit", 10, 1, MaxLimit);

        var page = await accountService.ListUsersAsync(query, role, isActive, 1, limit, cancellationToken);

        return ToolJson.Ok(new
        {
            total = page.TotalCount,
            users = page.Items.Select(user => new { user.FullName, user.Email, user.Roles, user.IsActive })
        });
    }
}
