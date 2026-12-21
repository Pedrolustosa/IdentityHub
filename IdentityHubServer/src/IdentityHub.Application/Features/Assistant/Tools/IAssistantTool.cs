using System.Text.Json;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Features.Assistant.Tools;

public interface IAssistantTool
{
    AiToolDefinition Definition { get; }

    string Permission { get; }

    Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken cancellationToken);
}
