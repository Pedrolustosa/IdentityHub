namespace IdentityHub.Application.Responses;

public record AssistantChatResponse(string Reply, IReadOnlyList<string> ToolsUsed);
