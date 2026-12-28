using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.AccessRequest.Commands;
using IdentityHub.Application.Features.AccessRequest.Handler;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Constants;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Persistence;
using IdentityHub.Infrastructure.Services;
using IdentityHub.Infrastructure.Settings;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Entity = IdentityHub.Domain.Entities.AccessRequest;
using IdentityHub.Application.Telemetry;

namespace IdentityHub.Tests;

public sealed class AccessRequestTestContext : IDisposable
{
    public const int PendingHours = 72;
    public const int MaxPending = 3;

    public const string Requester = "u-req";
    public const string Reviewer = "u-rev";
    public const string WeakReviewer = "u-weak";
    public const string AdminUser = "u-admin";

    public const string AdminRole = "r-admin";
    public const string SupportRole = "r-support";
    public const string AuditorRole = "r-auditor";
    public const string BillingRole = "r-billing";
    public const string AnalystRole = "r-analyst";
    public const string OpsRole = "r-ops";

    public static readonly DateTime Start = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static readonly Dictionary<string, string[]> UserRoles = new()
    {
        [Requester] = [Roles.User],
        [Reviewer] = [Roles.User, "Reviewer"],
        [WeakReviewer] = [Roles.User, "Approver"],
        [AdminUser] = [Roles.Admin]
    };

    private readonly SqliteConnection connection = new("DataSource=:memory:");
    private readonly ServiceProvider provider;
    private readonly IServiceScope scope;

    public AccessRequestTestContext(bool allowAdminRole = false, Action<IServiceCollection>? configure = null)
    {
        connection.Open();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite(connection));
        services.AddIdentityCore<ApplicationUser>()
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>();
        services.AddSingleton<IMemoryCache>(Cache);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton(Audit.Object);
        services.Configure<TwoFactorSettings>(_ => { });
        services.Configure<AccessRequestSettings>(options =>
        {
            options.AllowAdminRole = allowAdminRole;
            options.MaxPendingPerUser = MaxPending;
            options.PendingExpirationHours = PendingHours;
        });
        services.AddSingleton<PasswordDecoy>();
        services.AddScoped<IdentityService>();
        services.AddScoped<IAccountService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped<IRoleService>(provider => provider.GetRequiredService<IdentityService>());
        services.AddScoped(_ => TestData.LoginThrottle().Object);
        services.AddSingleton(new TotpKeyCipher(new EphemeralDataProtectionProvider()));
        services.AddScoped<IPermissionService, PermissionService>();
        services.AddSingleton<ISessionInvalidator>(Sessions);
        services.AddScoped<IAccessRequestRepository, AccessRequestRepository>();
        services.AddSingleton<IAuthMetrics>(Telemetry.Metrics);
        services.AddSingleton<ISecurityMetrics>(Telemetry.Metrics);
        services.AddSingleton<IOperationsMetrics>(Telemetry.Metrics);
        configure?.Invoke(services);

        provider = services.BuildServiceProvider();
        scope = provider.CreateScope();
        Context.Database.EnsureCreated();

        AddRole(AdminRole, Roles.Admin, true, false, null);
        AddRole("r-user", Roles.User, true, false, null);
        AddRole(SupportRole, "Support", false, true, 8, Permissions.UsersRead, Permissions.AuditRead);
        AddRole(AuditorRole, "Auditor", false, true, 24, Permissions.AuditRead);
        AddRole(BillingRole, "Billing", false, true, 4, Permissions.DashboardRead);
        AddRole(AnalystRole, "Analyst", false, true, 2, Permissions.AssistantUse);
        AddRole(OpsRole, "Ops", false, false, null, Permissions.UsersManage);
        AddRole("r-reviewer", "Reviewer", false, false, null,
            Permissions.AccessReview, Permissions.UsersRead, Permissions.AuditRead, Permissions.DashboardRead, Permissions.AssistantUse);
        AddRole("r-approver", "Approver", false, false, null, Permissions.AccessReview);

        AddUser(Requester, "requester@example.test", "r-user");
        AddUser(Reviewer, "reviewer@example.test", "r-user", "r-reviewer");
        AddUser(WeakReviewer, "weak@example.test", "r-user", "r-approver");
        AddUser(AdminUser, "admin@example.test", AdminRole);

        Context.SaveChanges();
        Context.ChangeTracker.Clear();
    }

    public ManualTimeProvider Clock { get; } = new(Start);

    public MetricCollector Telemetry { get; } = new();

    public Mock<IAuditService> Audit { get; } = new();

    public MemoryCache Cache { get; } = new(new MemoryCacheOptions());

    public IServiceProvider Services => scope.ServiceProvider;

    public AppDbContext Context => Services.GetRequiredService<AppDbContext>();

    public Task<int> TokenVersionAsync(string userId) =>
        Services.GetRequiredService<AppDbContext>().Users
            .Where(user => user.Id == userId).Select(user => user.TokenVersion).SingleAsync();

    public AccessRequestLock RequesterLock { get; } = new();

    public List<string> SessionEvents { get; } = [];

    private SessionFakes? sessions;

    private SessionFakes Sessions => sessions ??= new SessionFakes(SessionEvents.Add);

    public IPermissionService PermissionService => Services.GetRequiredService<IPermissionService>();

    public IdentityService Identity => Services.GetRequiredService<IdentityService>();

    public IServiceProvider Root => provider;

    public static IReadOnlyList<string> RolesOf(string userId) => UserRoles[userId];

    public void Dispose()
    {
        scope.Dispose();
        provider.Dispose();
        Cache.Dispose();
        connection.Dispose();
        Telemetry.Dispose();
    }

    public CreateAccessRequestCommandHandler CreateHandler(IServiceProvider? services = null) =>
        new(
            RepositoryOf(services),
            RequesterLock,
            AccountsOf(services),
            RolesOf(services),
            PermissionsOf(services),
            Sessions,
            Audit.Object,
            Telemetry.Metrics,
            Clock);

    public CancelAccessRequestCommandHandler CancelHandler(IServiceProvider? services = null) =>
        new(RepositoryOf(services), Audit.Object, Telemetry.Metrics, Clock);

    public ApproveAccessRequestCommandHandler ApproveHandler(IServiceProvider? services = null) =>
        new(
            RepositoryOf(services),
            AccountsOf(services),
            RolesOf(services),
            PermissionsOf(services),
            new PrivilegePolicy(
                PermissionsOf(services), AccountsOf(services), Mock.Of<IRegistrationPolicy>(), Audit.Object,
                Telemetry.Metrics),
            Sessions,
            Sessions,
            new FakeAuditedTransaction(Audit.Object),
            new AuditFailureRecorder(Audit.Object),
            Telemetry.Metrics,
            Clock);

    public DenyAccessRequestCommandHandler DenyHandler(IServiceProvider? services = null) =>
        new(
            RepositoryOf(services),
            AccountsOf(services),
            new FakeAuditedTransaction(Audit.Object),
            new AuditFailureRecorder(Audit.Object),
            Telemetry.Metrics,
            Clock);

    public RevokeAccessGrantCommandHandler RevokeHandler(IServiceProvider? services = null) =>
        new(RepositoryOf(services), PermissionsOf(services), Sessions, Sessions, new FakeAuditedTransaction(Audit.Object), new AuditFailureRecorder(Audit.Object), Telemetry.Metrics, Clock);

    public static CreateAccessRequestCommand CreateCommand(
        string roleId, int hours = 4, string reason = "Investigating incident 42", string requester = Requester) =>
        new(requester, roleId, hours, reason, MaxPending, PendingHours, null, null);

    public static ApproveAccessRequestCommand ApproveCommand(Guid id, int hours, string actor = Reviewer, string? note = null) =>
        new(id, hours, note, actor, RolesOf(actor), PendingHours, null, null);

    public static DenyAccessRequestCommand DenyCommand(Guid id, string note, string actor = Reviewer) =>
        new(id, note, actor, PendingHours, null, null);

    public static CancelAccessRequestCommand CancelCommand(Guid id, string requester = Requester) =>
        new(id, requester, PendingHours, null, null);

    public static RevokeAccessGrantCommand RevokeCommand(Guid id, string actor = Reviewer, string? note = null) =>
        new(id, note, actor, PendingHours, null, null);

    public async Task<AccessRequestDto> RequestAsync(string roleId, int hours = 4, string requester = Requester)
    {
        var result = await CreateHandler().HandleAsync(CreateCommand(roleId, hours, requester: requester), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error);
        return result.Value!;
    }

    public async Task<AccessRequestDto> GrantAsync(string roleId, int hours = 4, string requester = Requester)
    {
        var request = await RequestAsync(roleId, hours, requester);
        var result = await ApproveHandler().HandleAsync(ApproveCommand(request.Id, hours), CancellationToken.None);
        Assert.True(result.IsSuccess, result.Error);
        return result.Value!;
    }

    public Task<PermissionsResponse> PermissionsOfAsync(string userId) =>
        PermissionService.GetUserPermissionsAsync(userId, RolesOf(userId));

    public async Task<Entity> ReloadAsync(Guid id)
    {
        using var fresh = provider.CreateScope();
        return await fresh.ServiceProvider.GetRequiredService<AppDbContext>().AccessRequests.AsNoTracking().SingleAsync(item => item.Id == id);
    }

    public void AddRaw(Entity request)
    {
        Context.AccessRequests.Add(request);
        Context.SaveChanges();
        Context.ChangeTracker.Clear();
    }

    public static Entity Pending(string requester, string roleId, string roleName, DateTime createdAt) =>
        Entity.Create(
            Guid.NewGuid(), requester, $"{requester}@example.test", roleId, roleName, 2, "Investigating incident 42",
            createdAt);

    public static Entity Granted(string requester, string roleId, string roleName, DateTime startsAt, int hours)
    {
        var request = Pending(requester, roleId, roleName, startsAt);
        Assert.True(request.Approve(Reviewer, "reviewer@example.test", null, hours, startsAt));
        return request;
    }

    private IAccessRequestRepository RepositoryOf(IServiceProvider? services) =>
        (services ?? Services).GetRequiredService<IAccessRequestRepository>();

    private IAccountService AccountsOf(IServiceProvider? services) =>
        (services ?? Services).GetRequiredService<IAccountService>();

    private IRoleService RolesOf(IServiceProvider? services) =>
        (services ?? Services).GetRequiredService<IRoleService>();

    private IPermissionService PermissionsOf(IServiceProvider? services) =>
        (services ?? Services).GetRequiredService<IPermissionService>();

    private void AddRole(string id, string name, bool isSystem, bool isRequestable, int? maxGrantHours, params string[] permissions)
    {
        Context.Roles.Add(new ApplicationRole(name)
        {
            Id = id,
            NormalizedName = name.ToUpperInvariant(),
            IsSystem = isSystem,
            IsRequestable = isRequestable,
            MaxGrantHours = maxGrantHours
        });

        foreach (var permission in permissions)
        {
            Context.RolePermissions.Add(new RolePermission { RoleId = id, Permission = permission });
        }
    }

    private void AddUser(string id, string email, params string[] roleIds)
    {
        Context.Users.Add(new ApplicationUser
        {
            Id = id,
            FullName = id,
            Email = email,
            UserName = email,
            NormalizedEmail = email.ToUpperInvariant(),
            NormalizedUserName = email.ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString()
        });

        foreach (var roleId in roleIds)
        {
            Context.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = roleId });
        }
    }
}
