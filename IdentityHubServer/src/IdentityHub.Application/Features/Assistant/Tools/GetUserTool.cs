using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Assistant.Tools;

public class GetUserTool(IAccountService accountService) : IAssistantTool
{
    public string Permission => Permissions.UsersRead;

    public AiToolDefinition Definition { get; } = ToolJson.Define(
        "get_user",
        "Gets one user by exact email: name, email, phone number, roles and active status.",
        """{"type":"object","properties":{"email":{"type":"string","maxLength":256,"description":"The user's email."}},"required":["email"],"additionalProperties":false}""");

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var arguments = new ToolArguments(input, "email");
        var email = arguments.GetRequiredString("email", 256);

        var user = await accountService.FindByEmailAsync(email);

        if (user is null)
        {
            return ToolJson.Ok(new { found = false });
        }

        var isActive = await accountService.IsActiveAsync(user.Id);

        return ToolJson.Ok(new
        {
            found = true,
            user = new { user.FullName, user.Email, user.PhoneNumber, user.Roles, IsActive = isActive }
        });
    }
}
