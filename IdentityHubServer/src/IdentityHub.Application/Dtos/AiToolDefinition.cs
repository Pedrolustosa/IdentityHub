using System.Text.Json;

namespace IdentityHub.Application.Dtos;

public record AiToolDefinition(string Name, string Description, JsonElement InputSchema);
