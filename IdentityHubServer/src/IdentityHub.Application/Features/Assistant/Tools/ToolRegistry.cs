using System.Text.Json;
using IdentityHub.Application.Dtos;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Application.Features.Assistant.Tools;

public class ToolRegistry(IEnumerable<IAssistantTool> tools, ILogger<ToolRegistry> logger)
{
    private readonly IReadOnlyDictionary<string, IAssistantTool> byName =
        tools.ToDictionary(tool => tool.Definition.Name, StringComparer.Ordinal);

    public IReadOnlyList<AiToolDefinition> DefinitionsFor(AssistantCaller caller) =>
        byName.Values.Where(tool => caller.Has(tool.Permission)).Select(tool => tool.Definition).ToList();

    public bool Contains(string name)
    {
        return byName.ContainsKey(name);
    }

    public async Task<ToolResult> ExecuteAsync(
        AssistantCaller caller, string name, JsonElement input, CancellationToken cancellationToken)
    {
        if (!byName.TryGetValue(name, out var tool))
        {
            return ToolJson.Error($"Unknown tool '{name}'.");
        }

        if (!caller.Has(tool.Permission))
        {
            return ToolJson.Denied(tool.Permission);
        }

        try
        {
            return await tool.ExecuteAsync(input, cancellationToken);
        }
        catch (ToolArgumentException exception)
        {
            return ToolJson.Error(exception.Message);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "ASSISTANT_TOOL_FAILED tool={Tool} exception={ExceptionType}", tool.Definition.Name, exception.GetType().Name);
            return ToolJson.Error("The tool failed to run.");
        }
    }
}
