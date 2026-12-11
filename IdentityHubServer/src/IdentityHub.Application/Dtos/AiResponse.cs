using System.Text.Json;

namespace IdentityHub.Application.Dtos;

public record AiResponse(string? StopReason, string Text, IReadOnlyList<AiToolCall> ToolCalls, JsonElement Content);
