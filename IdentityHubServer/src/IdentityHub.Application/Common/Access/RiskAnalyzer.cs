using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Common.Access;

public static class RiskSeverity
{
    public const string Critical = "critical";
    public const string Warning = "warning";
    public const string Info = "info";

    public static int Rank(string severity)
    {
        return severity switch
        {
            Critical => 0,
            Warning => 1,
            _ => 2
        };
    }
}

public static class RiskCodes
{
    public const string LastAdminRemoved = "last_admin_removed";
    public const string AuthorWouldLoseRolesManage = "author_would_lose_roles_manage";
    public const string UserLeftWithoutRoles = "user_left_without_roles";
    public const string SensitivePermissionGained = "sensitive_permission_gained";
    public const string BulkAccessLoss = "bulk_access_loss";
    public const string ChangeRejected = "change_rejected";
}

public sealed record AccessRisk(string Code, string Severity, IReadOnlyList<string> Subjects);

public static class RiskAnalyzer
{
    public const int MaxSubjects = 20;
    public const int BulkLossThreshold = 10;

    public static IReadOnlyList<AccessRisk> Analyze(
        AccessSnapshot before, AccessSnapshot after, IReadOnlyList<ScenarioOutcome> outcomes, string actorUserId)
    {
        var risks = new List<AccessRisk>();
        var adminsBefore = ActiveAdmins(before);

        if (adminsBefore.Count > 0 && ActiveAdmins(after).Count == 0)
        {
            risks.Add(Risk(RiskCodes.LastAdminRemoved, RiskSeverity.Critical, adminsBefore));
        }

        var actorBefore = before.FindUser(actorUserId);
        var actorAfter = after.FindUser(actorUserId);

        if (actorBefore is not null
            && actorAfter is not null
            && AccessEvaluator.EffectiveSet(before, actorBefore).Contains(Permissions.RolesManage)
            && !AccessEvaluator.EffectiveSet(after, actorAfter).Contains(Permissions.RolesManage))
        {
            risks.Add(Risk(RiskCodes.AuthorWouldLoseRolesManage, RiskSeverity.Critical, [actorUserId]));
        }

        var withoutRoles = before.Users.Values
            .Where(user => user.Roles.Count > 0 && after.FindUser(user.Id)?.Roles.Count == 0)
            .Select(user => user.Id)
            .ToList();

        if (withoutRoles.Count > 0)
        {
            risks.Add(Risk(RiskCodes.UserLeftWithoutRoles, RiskSeverity.Warning, withoutRoles));
        }

        var impacts = AccessEvaluator.Diff(before, after);
        var sensitive = impacts
            .Where(impact => impact.Gained.Any(after.IsSensitive))
            .Select(impact => impact.UserId)
            .ToList();

        if (sensitive.Count > 0)
        {
            risks.Add(Risk(RiskCodes.SensitivePermissionGained, RiskSeverity.Warning, sensitive));
        }

        var losing = impacts.Where(impact => impact.Lost.Count > 0).Select(impact => impact.UserId).ToList();

        if (losing.Count > BulkLossThreshold)
        {
            risks.Add(Risk(RiskCodes.BulkAccessLoss, RiskSeverity.Warning, losing));
        }

        var rejected = outcomes
            .Where(outcome => outcome.Status == ScenarioChangeStatus.Rejected && outcome.Code is not null)
            .Select(outcome => outcome.Code!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (rejected.Count > 0)
        {
            risks.Add(Risk(RiskCodes.ChangeRejected, RiskSeverity.Info, rejected));
        }

        return risks.OrderBy(risk => RiskSeverity.Rank(risk.Severity)).ToList();
    }

    private static List<string> ActiveAdmins(AccessSnapshot snapshot)
    {
        return snapshot.Users.Values
            .Where(user => user.IsActive && AccessEvaluator.IsAdmin(user))
            .Select(user => user.Id)
            .ToList();
    }

    private static AccessRisk Risk(string code, string severity, IEnumerable<string> subjects)
    {
        return new AccessRisk(code, severity, subjects.Take(MaxSubjects).ToList());
    }
}
