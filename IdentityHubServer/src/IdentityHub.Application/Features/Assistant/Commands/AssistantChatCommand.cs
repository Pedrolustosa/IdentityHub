using IdentityHub.Application.Requests;

namespace IdentityHub.Application.Features.Assistant.Commands;

public record AssistantChatCommand(
    IReadOnlyList<AssistantMessageRequest> Messages,
    string Language,
    string UserId,
    IReadOnlyList<string> Roles,
    string? UserAgent,
    string? IpAddress);
