using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;

namespace IdentityHub.Tests;

public sealed class FakeAiClient : IAiClient
{
    private readonly Queue<Func<Result<AiResponse>>> responses = new();

    public bool IsEnabled { get; set; } = true;

    public int MaxToolRounds { get; set; } = 5;

    public List<IReadOnlyList<AiMessage>> Calls { get; } = [];

    public List<IReadOnlyList<string>> OfferedTools { get; } = [];

    public FakeAiClient Returns(Func<Result<AiResponse>> response)
    {
        responses.Enqueue(response);
        return this;
    }

    public FakeAiClient ReturnsText(string text)
    {
        return Returns(() => Result<AiResponse>.Success(Text(text)));
    }

    public FakeAiClient ReturnsToolCall(string id, string name, string input, string? text = null)
    {
        return Returns(() => Result<AiResponse>.Success(ToolCall(id, name, input, text)));
    }

    public Task<Result<AiResponse>> SendAsync(
        string system,
        IReadOnlyList<AiMessage> messages,
        IReadOnlyList<AiToolDefinition> tools,
        CancellationToken cancellationToken)
    {
        Calls.Add(messages.ToList());
        OfferedTools.Add(tools.Select(tool => tool.Name).ToList());
        var next = responses.Count > 1 ? responses.Dequeue() : responses.Peek();
        return Task.FromResult(next());
    }

    public static AiResponse Text(string text)
    {
        var content = JsonSerializer.SerializeToElement(new[] { new { type = "text", text } });
        return new AiResponse("end_turn", text, [], content);
    }

    public static AiResponse ToolCall(string id, string name, string input, string? text = null)
    {
        var inputElement = JsonDocument.Parse(input).RootElement.Clone();
        var blocks = new List<object>();

        if (text is not null)
        {
            blocks.Add(new { type = "text", text });
        }

        blocks.Add(new { type = "tool_use", id, name, input = inputElement });

        return new AiResponse(
            "tool_use",
            text ?? string.Empty,
            [new AiToolCall(id, name, inputElement)],
            JsonSerializer.SerializeToElement(blocks));
    }
}
