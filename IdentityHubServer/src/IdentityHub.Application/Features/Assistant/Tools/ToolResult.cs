namespace IdentityHub.Application.Features.Assistant.Tools;

public record ToolResult(string Content, bool IsError, string? DeniedPermission = null);
