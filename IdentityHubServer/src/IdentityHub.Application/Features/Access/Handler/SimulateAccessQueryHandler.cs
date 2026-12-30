using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Application.Responses;

namespace IdentityHub.Application.Features.Access.Handler;

public class SimulateAccessQueryHandler(AccessInspector inspector) : IQueryHandler<SimulateAccessQuery, SimulationResponse>
{
    public const int MaxAffectedUsersListed = 200;

    public async Task<Result<SimulationResponse>> HandleAsync(SimulateAccessQuery query, CancellationToken cancellationToken)
    {
        var outcome = await inspector.SimulateAsync(query.Changes, query.ActorUserId, query.ActorIsAdmin, cancellationToken);

        if (!outcome.IsSuccess)
        {
            return Result<SimulationResponse>.Failure(outcome.Kind!.Value, outcome.Error!, outcome.Code!);
        }

        var simulation = outcome.Value!;
        var before = simulation.Before;

        var changes = simulation.Result.Outcomes
            .Select(item => new ScenarioChangeResultDto(
                item.Change.Type, item.Change.UserId, item.Change.RoleName, item.Change.Permission, item.Status, item.Code))
            .ToList();

        var affected = simulation.Impacts
            .Select(impact => (Impact: impact, User: before.FindUser(impact.UserId)!))
            .OrderBy(item => SearchText.Normalize(item.User.FullName), StringComparer.Ordinal)
            .ThenBy(item => item.User.Email, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var listed = affected
            .Take(MaxAffectedUsersListed)
            .Select(item => new AffectedUserDto(
                item.User.Id,
                item.User.FullName,
                item.User.Email,
                item.Impact.RolesBefore,
                item.Impact.RolesAfter,
                item.Impact.Gained,
                item.Impact.Lost))
            .ToList();

        var summary = new SimulationSummaryDto(
            affected.Count,
            simulation.Impacts.Count(impact => impact.Gained.Count > 0),
            simulation.Impacts.Count(impact => impact.Lost.Count > 0),
            changes.Count(change => change.Status == ScenarioChangeStatus.Rejected));

        var risks = simulation.Risks
            .Select(risk => new AccessRiskDto(
                risk.Code,
                risk.Severity,
                risk.Subjects.Select(subject => before.FindUser(subject)?.FullName ?? subject).ToList()))
            .ToList();

        return Result<SimulationResponse>.Success(
            new SimulationResponse(changes, summary, listed, affected.Count - listed.Count, risks));
    }
}
