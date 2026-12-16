using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common.Access;
using IdentityHub.Application.Features.Access.Handler;
using IdentityHub.Application.Features.Access.Query;
using IdentityHub.Domain.Constants;
using Moq;
using static IdentityHub.Tests.AccessTestData;

namespace IdentityHub.Tests;

public class PermissionHoldersTemporaryTests
{
    [Fact]
    public async Task TemporaryGrant_AppearsWithSourceAndExpiry()
    {
        var expires = new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc);
        var requestId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var reader = new Mock<IAccessSnapshotReader>();
        var user = User("temp-1", Roles.User) with
        {
            FullName = "Temp Holder",
            TemporaryGrants = [new AccessTemporaryGrant(Support, expires, requestId)]
        };

        reader.Setup(item => item.LoadRolesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(DefaultRoles());
        reader.Setup(item => item.ListPermissionCandidateIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["temp-1"]);
        reader.Setup(item => item.LoadUsersAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([user]);

        var result = await new ListPermissionHoldersQueryHandler(reader.Object)
            .HandleAsync(new ListPermissionHoldersQuery(Permissions.UsersRead, 1, 20), CancellationToken.None);

        var holder = Assert.Single(result.Value!.Items);
        var source = Assert.Single(holder.Sources);
        Assert.Equal(ListPermissionHoldersQueryHandler.TemporarySource, source.Type);
        Assert.Equal(Support, source.RoleName);
        Assert.Equal(requestId, source.RequestId);
        Assert.Equal(expires, source.ExpiresAt);
    }

    [Fact]
    public async Task ExpiredTemporaryGrant_FilteredByReader_IsNotListed()
    {
        var reader = new Mock<IAccessSnapshotReader>();
        var user = User("temp-2", Roles.User);

        reader.Setup(item => item.LoadRolesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(DefaultRoles());
        reader.Setup(item => item.ListPermissionCandidateIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        reader.Setup(item => item.LoadUsersAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([user]);

        var result = await new ListPermissionHoldersQueryHandler(reader.Object)
            .HandleAsync(new ListPermissionHoldersQuery(Permissions.UsersRead, 1, 20), CancellationToken.None);

        Assert.Empty(result.Value!.Items);
    }

    [Fact]
    public async Task RoleAndTemporary_AppearOnceWithBothSources()
    {
        var expires = DateTime.UtcNow.AddHours(2);
        var reader = new Mock<IAccessSnapshotReader>();
        var user = User("both", Support) with
        {
            FullName = "Both Sources",
            TemporaryGrants = [new AccessTemporaryGrant(Support, expires, Guid.NewGuid())]
        };

        reader.Setup(item => item.LoadRolesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(DefaultRoles());
        reader.Setup(item => item.ListPermissionCandidateIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(["both"]);
        reader.Setup(item => item.LoadUsersAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([user]);

        var result = await new ListPermissionHoldersQueryHandler(reader.Object)
            .HandleAsync(new ListPermissionHoldersQuery(Permissions.UsersRead, 1, 20), CancellationToken.None);

        var holder = Assert.Single(result.Value!.Items);
        Assert.Equal(2, holder.Sources.Count);
        Assert.Contains(holder.Sources, source => source.Type == ListPermissionHoldersQueryHandler.RoleSource);
        Assert.Contains(holder.Sources, source => source.Type == ListPermissionHoldersQueryHandler.TemporarySource);
    }

    [Fact]
    public async Task Holders_MatchAccessEvaluator()
    {
        var roles = DefaultRoles();
        var users = new[]
        {
            User("admin", Roles.Admin),
            User("support", Support),
            User("temp", Roles.User) with
            {
                TemporaryGrants = [new AccessTemporaryGrant(Support, DateTime.UtcNow.AddHours(1), Guid.NewGuid())]
            },
            User("plain", Roles.User),
            Inactive("gone", Support)
        };
        var snapshot = new AccessSnapshot(roles, users);
        var reader = new Mock<IAccessSnapshotReader>();

        reader.Setup(item => item.LoadRolesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(roles);
        reader.Setup(item => item.ListPermissionCandidateIdsAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(users.Select(user => user.Id).ToList());
        reader.Setup(item => item.LoadUsersAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(users);

        var holders = (await new ListPermissionHoldersQueryHandler(reader.Object)
            .HandleAsync(new ListPermissionHoldersQuery(Permissions.UsersRead, 1, 100), CancellationToken.None))
            .Value!.Items.Select(item => item.UserId).Order(StringComparer.Ordinal).ToList();

        var expected = users
            .Where(user => AccessEvaluator.Check(snapshot, user, Permissions.UsersRead).Allowed)
            .Select(user => user.Id)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(expected, holders);
    }
}
