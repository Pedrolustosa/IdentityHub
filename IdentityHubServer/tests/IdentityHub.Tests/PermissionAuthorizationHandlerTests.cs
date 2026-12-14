using System.Security.Claims;
using IdentityHub.Api.Authorization;
using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Moq;

namespace IdentityHub.Tests;

public class PermissionAuthorizationHandlerTests
{
    private readonly Mock<IPermissionService> permissions = new();

    private static ClaimsPrincipal Principal(params string[] roles)
    {
        var claims = roles.Select(role => new Claim("role", role)).Append(new Claim("sub", "user-1"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", "name", "role"));
    }

    private async Task<bool> AuthorizeAsync(ClaimsPrincipal user, string permission)
    {
        var requirement = new PermissionRequirement(permission);
        var context = new AuthorizationHandlerContext([requirement], user, null);

        await new PermissionAuthorizationHandler(permissions.Object).HandleAsync(context);

        return context.HasSucceeded;
    }

    [Fact]
    public async Task Succeeds_WhenRolesGrantThePermission()
    {
        permissions.Setup(service => service.HasUserPermissionAsync(
                "user-1",
                It.Is<IEnumerable<string>>(roles => roles.SequenceEqual(new[] { "Support" })),
                Permissions.AuditRead,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        Assert.True(await AuthorizeAsync(Principal("Support"), Permissions.AuditRead));
    }

    [Fact]
    public async Task Fails_WhenRolesDoNotGrantThePermission()
    {
        permissions.Setup(service => service.HasUserPermissionAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), Permissions.UsersManage, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        Assert.False(await AuthorizeAsync(Principal("Support"), Permissions.UsersManage));
    }

    [Fact]
    public async Task Fails_ForAnonymousUser()
    {
        Assert.False(await AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), Permissions.UsersRead));
        permissions.Verify(
            service => service.HasUserPermissionAsync(
                It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task PolicyProvider_BuildsPermissionPolicy_AndDelegatesOtherNames()
    {
        var provider = new PermissionPolicyProvider(Options.Create(new AuthorizationOptions()));

        var policy = await provider.GetPolicyAsync(new HasPermissionAttribute(Permissions.RolesManage).Policy!);

        Assert.NotNull(policy);
        var requirement = Assert.Single(policy.Requirements.OfType<PermissionRequirement>());
        Assert.Equal(Permissions.RolesManage, requirement.Permission);
        Assert.Null(await provider.GetPolicyAsync("unknown-policy"));
    }
}
