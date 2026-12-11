namespace IdentityHub.Application.Features.Dashboard.Query;

public record GetDashboardQuery(int Days);

public static class DashboardPeriods
{
    public const int Default = 7;

    public static readonly IReadOnlyList<int> Allowed = [7, 30, 90];
}
