using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Assistant.Commands;
using IdentityHub.Application.Features.Assistant.Tools;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Application.Features.Assistant.Handler;

public class AssistantChatCommandHandler(
    IAiClient ai,
    ToolRegistry tools,
    IPermissionService permissions,
    IAuditService audit,
    ILogger<AssistantChatCommandHandler> logger)
    : ICommandHandler<AssistantChatCommand, AssistantChatResponse>
{
    public async Task<Result<AssistantChatResponse>> HandleAsync(
        AssistantChatCommand command, CancellationToken cancellationToken)
    {
        if (!ai.IsEnabled)
        {
            return Result<AssistantChatResponse>.Failure(
                ErrorKind.Unavailable, "The assistant is not configured.", ErrorCodes.AiDisabled);
        }

        var system = AssistantPrompt.Build(command.Language, DateTime.UtcNow);
        var caller = AssistantCaller.From(
            command.UserId, await permissions.GetUserPermissionsAsync(command.UserId, command.Roles, cancellationToken));
        var definitions = tools.DefinitionsFor(caller);
        var messages = command.Messages.Select(message => AiMessage.FromText(message.Role, message.Content)).ToList();
        var toolsUsed = new List<string>();
        var texts = new List<string>();
        var rounds = 0;
        string reply;

        while (true)
        {
            var response = await SendAsync(system, messages, definitions, cancellationToken);

            if (response is null)
            {
                return Result<AssistantChatResponse>.Failure(
                    ErrorKind.BadGateway, "The assistant is unavailable right now.", ErrorCodes.AiUnavailable);
            }

            if (!string.IsNullOrWhiteSpace(response.Text))
            {
                texts.Add(response.Text.Trim());
            }

            if (response.StopReason != "tool_use" || response.ToolCalls.Count == 0)
            {
                reply = texts.Count > 0 ? texts[^1] : AssistantPrompt.EmptyReply(command.Language);
                break;
            }

            if (rounds >= ai.MaxToolRounds)
            {
                var partial = texts.Count > 0 ? string.Join("\n\n", texts) : AssistantPrompt.EmptyReply(command.Language);
                reply = $"{partial}\n\n{AssistantPrompt.RoundLimitWarning(command.Language)}";
                break;
            }

            rounds++;
            messages.Add(new AiMessage("assistant", response.Content));
            var results = await RunToolsAsync(command, caller, response.ToolCalls, toolsUsed, cancellationToken);
            messages.Add(new AiMessage("user", results));
        }

        await audit.TryRecordAsync(new AuditEntry(
            AuditAction.AssistantQuery,
            command.UserId,
            null,
            null,
            null,
            command.IpAddress,
            command.UserAgent,
            toolsUsed.Count > 0 ? string.Join(", ", toolsUsed) : "none",
            true), cancellationToken);

        return Result<AssistantChatResponse>.Success(new AssistantChatResponse(reply, toolsUsed));
    }

    private async Task<AiResponse?> SendAsync(
        string system,
        IReadOnlyList<AiMessage> messages,
        IReadOnlyList<AiToolDefinition> definitions,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await ai.SendAsync(system, messages, definitions, cancellationToken);
            return result.IsSuccess ? result.Value : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "ASSISTANT_CHAT_FAILED operation={Operation} exception={ExceptionType}",
                "assistant.chat",
                exception.GetType().Name);
            return null;
        }
    }

    private async Task<JsonElement> RunToolsAsync(
        AssistantChatCommand command,
        AssistantCaller caller,
        IReadOnlyList<AiToolCall> calls,
        List<string> toolsUsed,
        CancellationToken cancellationToken)
    {
        var results = new List<object>();

        foreach (var call in calls)
        {
            var result = await tools.ExecuteAsync(caller, call.Name, call.Input, cancellationToken);

            if (result.DeniedPermission is not null)
            {
                await audit.TryRecordAsync(new AuditEntry(
                    AuditAction.AssistantToolDenied,
                    command.UserId,
                    null,
                    null,
                    null,
                    command.IpAddress,
                    command.UserAgent,
                    $"tool {call.Name}; missing {result.DeniedPermission}",
                    false), cancellationToken);
            }
            else if (tools.Contains(call.Name) && !toolsUsed.Contains(call.Name))
            {
                toolsUsed.Add(call.Name);
            }

            results.Add(new
            {
                type = "tool_result",
                tool_use_id = call.Id,
                content = result.Content,
                is_error = result.IsError
            });
        }

        return JsonSerializer.SerializeToElement(results);
    }
}
