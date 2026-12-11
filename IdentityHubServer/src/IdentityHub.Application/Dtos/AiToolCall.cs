using System.Text.Json;

namespace IdentityHub.Application.Dtos;

public record AiToolCall(string Id, string Name, JsonElement Input);
