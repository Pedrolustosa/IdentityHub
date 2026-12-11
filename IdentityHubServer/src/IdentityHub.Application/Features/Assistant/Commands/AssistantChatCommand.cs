using IdentityHub.Application.Requests;

namespace IdentityHub.Application.Features.Assistant.Commands;

public record AssistantChatCommand(
    IReadOnlyList<AssistantMessageRequest> Messages,
    string Language,
    string UserId,
    string? UserAgent,
    string? IpAddress);
