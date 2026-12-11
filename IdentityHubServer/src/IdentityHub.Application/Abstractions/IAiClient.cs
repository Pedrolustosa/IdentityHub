using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Abstractions;

public interface IAiClient
{
    bool IsEnabled { get; }

    int MaxToolRounds { get; }

    Task<Result<AiResponse>> SendAsync(
        string system,
        IReadOnlyList<AiMessage> messages,
        IReadOnlyList<AiToolDefinition> tools,
        CancellationToken cancellationToken);
}
