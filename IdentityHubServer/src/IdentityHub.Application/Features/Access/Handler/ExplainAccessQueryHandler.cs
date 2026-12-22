using System.Text.Json;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Application.Responses;
using Microsoft.Extensions.Logging;

namespace IdentityHub.Application.Features.Access.Handler;

public class ExplainAccessQueryHandler(
    IAiClient ai, AccessInspector inspector, ILogger<ExplainAccessQueryHandler> logger)
    : IQueryHandler<ExplainAccessQuery, ExplainResponse>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<ExplainResponse>> HandleAsync(ExplainAccessQuery query, CancellationToken cancellationToken)
    {
        if (!ai.IsEnabled)
        {
            return Result<ExplainResponse>.Failure(
                ErrorKind.Unavailable, "The assistant is not configured.", ErrorCodes.AiDisabled);
        }

        if ((query.Check is null) == (query.Simulate is null))
        {
            return Result<ExplainResponse>.Failure(ErrorKind.Validation, "Send exactly one of check or simulate.", ErrorCodes.InvalidExplainRequest);
        }

        var anonymizer = new AccessAnonymizer();
        string kind;
        string data;

        if (query.Check is not null)
        {
            var outcome = await inspector.CheckAsync(query.Check.UserId, query.Check.Permission, cancellationToken);

            if (!outcome.IsSuccess)
            {
                return Result<ExplainResponse>.Failure(outcome.Kind!.Value, outcome.Error!, outcome.Code!);
            }

            kind = "access check";
            data = BuildCheckData(outcome.Value!, query.Check.Permission.Trim(), anonymizer);
        }
        else
        {
            var simulate = query.Simulate!;
            var outcome = await inspector.SimulateAsync(
                simulate.Changes, simulate.ActorUserId, simulate.ActorIsAdmin, cancellationToken);

            if (!outcome.IsSuccess)
            {
                return Result<ExplainResponse>.Failure(outcome.Kind!.Value, outcome.Error!, outcome.Code!);
            }

            kind = "access simulation";
            data = BuildSimulationData(outcome.Value!, anonymizer);
        }

        var response = await SendAsync(
            AccessExplainPrompt.Build(query.Language),
            [AiMessage.FromText("user", AccessExplainPrompt.UserMessage(kind, data))],
            cancellationToken);

        if (response is null || string.IsNullOrWhiteSpace(response.Text))
        {
            return Result<ExplainResponse>.Failure(
                ErrorKind.BadGateway, "The assistant is unavailable right now.", ErrorCodes.AiUnavailable);
        }

        return Result<ExplainResponse>.Success(new ExplainResponse(anonymizer.Restore(Shorten(response.Text))));
    }

    private static string BuildCheckData(AccessCheckOutcome outcome, string permission, AccessAnonymizer anonymizer)
    {
        var result = outcome.Result;

        return JsonSerializer.Serialize(new
        {
            user = anonymizer.Label(outcome.User),
            active = outcome.User.IsActive,
            roles = AccessEvaluator.OrderedRoles(outcome.User),
            permission,
            allowed = result.Allowed,
            decision = result.Decision,
            trace = result.Trace.Select(step => new { role = step.Role, grants = step.Grants }),
            grantableBy = result.GrantableBy
        }, JsonOptions);
    }

    private static string BuildSimulationData(AccessSimulationOutcome outcome, AccessAnonymizer anonymizer)
    {
        var before = outcome.Before;

        return JsonSerializer.Serialize(new
        {
            changes = outcome.Result.Outcomes.Select(item => new
            {
                type = item.Change.Type,
                user = item.Change.UserId is null ? null : anonymizer.Label(before, item.Change.UserId),
                role = item.Change.RoleName,
                permission = item.Change.Permission,
                status = item.Status,
                code = item.Code
            }),
            summary = new
            {
                affectedUsers = outcome.Impacts.Count,
                usersGainingAccess = outcome.Impacts.Count(impact => impact.Gained.Count > 0),
                usersLosingAccess = outcome.Impacts.Count(impact => impact.Lost.Count > 0),
                rejectedChanges = outcome.Result.Outcomes.Count(item => item.Status == ScenarioChangeStatus.Rejected)
            },
            affectedUsers = outcome.Impacts
                .Take(SimulateAccessQueryHandler.MaxAffectedUsersListed)
                .Select(impact => new
                {
                    user = anonymizer.Label(before, impact.UserId),
                    rolesBefore = impact.RolesBefore,
                    rolesAfter = impact.RolesAfter,
                    gained = impact.Gained,
                    lost = impact.Lost
                }),
            risks = outcome.Risks.Select(risk => new
            {
                code = risk.Code,
                severity = risk.Severity,
                subjects = risk.Subjects.Select(subject =>
                    before.FindUser(subject) is null ? subject : anonymizer.Label(before, subject))
            })
        }, JsonOptions);
    }

    private static string Shorten(string text)
    {
        var lines = text
            .Replace("\r\n", "\n")
            .Split('\n')
            .Select(line => line.TrimEnd())
            .Where(line => line.Length > 0)
            .Take(AccessExplainPrompt.MaxLines);

        return string.Join('\n', lines).Trim();
    }

    private async Task<AiResponse?> SendAsync(
        string system, IReadOnlyList<AiMessage> messages, CancellationToken cancellationToken)
    {
        try
        {
            var result = await ai.SendAsync(system, messages, [], cancellationToken);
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
                "access.explain",
                exception.GetType().Name);
            return null;
        }
    }
}
