using System.Net.Http.Json;
using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Services;

public class AnthropicAiClient(HttpClient httpClient, IOptions<AiSettings> options, ILogger<AnthropicAiClient> logger)
    : IAiClient
{
    public const string ApiVersion = "2026-10-21";

    private readonly AiSettings settings = options.Value;

    public bool IsEnabled =>
        string.Equals(settings.Provider, AiSettings.AnthropicProvider, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(settings.ApiKey)
        && !string.IsNullOrWhiteSpace(settings.Model);

    public int MaxToolRounds => Math.Max(settings.MaxToolRounds, 1);

    public async Task<Result<AiResponse>> SendAsync(
        string system,
        IReadOnlyList<AiMessage> messages,
        IReadOnlyList<AiToolDefinition> tools,
        CancellationToken cancellationToken)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = settings.Model,
            ["max_tokens"] = settings.MaxTokens,
            ["system"] = system,
            ["output_config"] = new { effort = "low" },
            ["messages"] = messages.Select(message => new { role = message.Role, content = message.Content }),
            ["tools"] = tools.Select(tool => new
            {
                name = tool.Name,
                description = tool.Description,
                input_schema = tool.InputSchema
            })
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/messages")
        {
            Content = JsonContent.Create(body)
        };

        request.Headers.Add("x-api-key", settings.ApiKey);
        request.Headers.Add("anthropic-version", ApiVersion);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("AI provider returned status {StatusCode}.", (int)response.StatusCode);
                return Unavailable();
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            return Result<AiResponse>.Success(Parse(document.RootElement));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogWarning("AI provider request failed: {ErrorType}.", exception.GetType().Name);
            return Unavailable();
        }
    }

    private static AiResponse Parse(JsonElement root)
    {
        var content = root.GetProperty("content").Clone();
        var stopReason = root.TryGetProperty("stop_reason", out var stop) && stop.ValueKind == JsonValueKind.String
            ? stop.GetString()
            : null;

        var texts = new List<string>();
        var calls = new List<AiToolCall>();

        foreach (var block in content.EnumerateArray())
        {
            switch (block.GetProperty("type").GetString())
            {
                case "text":
                    texts.Add(block.GetProperty("text").GetString() ?? string.Empty);
                    break;
                case "tool_use":
                    calls.Add(new AiToolCall(
                        block.GetProperty("id").GetString()!,
                        block.GetProperty("name").GetString()!,
                        block.TryGetProperty("input", out var input) ? input.Clone() : default));
                    break;
            }
        }

        return new AiResponse(stopReason, string.Join("\n", texts).Trim(), calls, content);
    }

    private static Result<AiResponse> Unavailable()
    {
        return Result<AiResponse>.Failure(ErrorKind.BadGateway, "AI provider unavailable.", ErrorCodes.AiUnavailable);
    }
}
