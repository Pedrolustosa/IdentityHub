using System.Text.Json;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Features.Assistant.Tools;

public static class ToolJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static ToolResult Ok(object value)
    {
        return new ToolResult(JsonSerializer.Serialize(value, Options), false);
    }

    public static ToolResult Error(string message)
    {
        return new ToolResult(JsonSerializer.Serialize(new { error = message }, Options), true);
    }

    public static ToolResult Denied(string permission)
    {
        return new ToolResult(
            JsonSerializer.Serialize(new { error = "permission_denied", permission }, Options), true, permission);
    }

    public static AiToolDefinition Define(string name, string description, string schema)
    {
        using var document = JsonDocument.Parse(schema);
        return new AiToolDefinition(name, description, document.RootElement.Clone());
    }
}
