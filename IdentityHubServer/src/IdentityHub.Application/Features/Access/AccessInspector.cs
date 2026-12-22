using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Common.Access;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Access;

public sealed record AccessCheckOutcome(AccessUser User, AccessCheckResult Result);

public sealed record AccessSimulationOutcome(
    AccessSnapshot Before, ScenarioResult Result, IReadOnlyList<UserImpact> Impacts, IReadOnlyList<AccessRisk> Risks);

public class AccessInspector(IAccessSnapshotReader reader)
{
    public const int MaxChanges = 20;
    public const int MaxAffectedUsers = 500;

    public async Task<Result<AccessCheckOutcome>> CheckAsync(
        string userId, string permission, CancellationToken cancellationToken)
    {
        var normalized = permission.Trim();

        if (!Permissions.IsKnown(normalized))
        {
            return Result<AccessCheckOutcome>.Failure(
                ErrorKind.Validation, "Unknown permission.", ErrorCodes.UnknownPermission);
        }

        var user = await reader.FindUserAsync(userId, cancellationToken);

        if (user is null)
        {
            return Result<AccessCheckOutcome>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound);
        }

        var snapshot = new AccessSnapshot(await reader.LoadRolesAsync(cancellationToken), [user]);
        var current = snapshot.FindUser(user.Id)!;

        return Result<AccessCheckOutcome>.Success(
            new AccessCheckOutcome(current, AccessEvaluator.Check(snapshot, current, normalized)));
    }

    public async Task<Result<AccessSimulationOutcome>> SimulateAsync(
        IReadOnlyList<ScenarioChange> changes, string actorUserId, bool actorIsAdmin, CancellationToken cancellationToken)
    {
        if (changes.Count is 0 or > MaxChanges)
        {
            return Result<AccessSimulationOutcome>.Failure(
                ErrorKind.Validation, $"Send between 1 and {MaxChanges} changes.", ErrorCodes.InvalidSimulationChanges);
        }

        if (changes.Any(change => !ScenarioChangeTypes.IsKnown(change.Type)))
        {
            return Result<AccessSimulationOutcome>.Failure(ErrorKind.Validation, "Unknown change type.", ErrorCodes.UnknownChangeType);
        }

        var roles = await reader.LoadRolesAsync(cancellationToken);
        var catalog = new AccessSnapshot(roles, []);
        var userIds = new HashSet<string>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(actorUserId))
        {
            userIds.Add(actorUserId);
        }

        foreach (var change in changes.Where(change => !string.IsNullOrWhiteSpace(change.UserId)))
        {
            userIds.Add(change.UserId!.Trim());
        }

        foreach (var roleName in TouchedRoles(changes, catalog))
        {
            userIds.UnionWith(await reader.GetUserIdsByRoleAsync(roleName, MaxAffectedUsers + 1, cancellationToken));

            if (userIds.Count > MaxAffectedUsers)
            {
                return TooBroad();
            }
        }

        if (userIds.Count > MaxAffectedUsers)
        {
            return TooBroad();
        }

        var before = new AccessSnapshot(roles, await reader.LoadUsersAsync(userIds, cancellationToken));
        var result = ScenarioApplier.Apply(before, changes, actorIsAdmin);
        var impacts = AccessEvaluator.Diff(before, result.Snapshot);
        var risks = RiskAnalyzer.Analyze(before, result.Snapshot, result.Outcomes, actorUserId);

        return Result<AccessSimulationOutcome>.Success(new AccessSimulationOutcome(before, result, impacts, risks));
    }

    private static HashSet<string> TouchedRoles(IEnumerable<ScenarioChange> changes, AccessSnapshot catalog)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var change in changes)
        {
            var role = catalog.FindRole(change.RoleName);

            if (change.Type is ScenarioChangeTypes.GrantPermission
                    or ScenarioChangeTypes.RevokePermission
                    or ScenarioChangeTypes.DeleteRole
                && role is not null
                && !AccessEvaluator.IsAdminRole(role.Name))
            {
                names.Add(role.Name);
            }

            if (change.Type == ScenarioChangeTypes.DeactivateUser
                || (change.Type == ScenarioChangeTypes.RemoveRole && role is not null && AccessEvaluator.IsAdminRole(role.Name)))
            {
                names.Add(catalog.FindRole(Roles.Admin)?.Name ?? Roles.Admin);
            }
        }

        return names;
    }

    private static Result<AccessSimulationOutcome> TooBroad()
    {
        return Result<AccessSimulationOutcome>.Failure(
            ErrorKind.Validation,
            $"The simulation affects more than {MaxAffectedUsers} users.",
            ErrorCodes.SimulationTooBroad);
    }
}
