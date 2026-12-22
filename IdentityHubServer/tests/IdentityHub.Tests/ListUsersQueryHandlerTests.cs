using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Application.Features.Users.Query;
using IdentityHub.Application.Responses;
using Moq;

namespace IdentityHub.Tests;

public class ListUsersQueryHandlerTests
{
    private readonly Mock<IAccountService> accountService = new();
    private readonly Mock<IRoleService> roleService = new();

    [Fact]
    public async Task List_ForwardsFiltersAndPagination_AndReturnsPagedResponse()
    {
        var page = new PagedResponse<UserListItemDto>(
            [new UserListItemDto("user-1", "Test User", "test@identityhub.dev", null, ["Admin"], true)], 2, 5, 6, 2);

        roleService.Setup(service => service.RoleNameExistsAsync("Admin", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        accountService.Setup(service => service.ListUsersAsync("test", "Admin", true, 2, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await new ListUsersQueryHandler(accountService.Object, roleService.Object).HandleAsync(
            new ListUsersQuery("test", "Admin", true, 2, 5), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Same(page, result.Value);
        accountService.Verify(
            service => service.ListUsersAsync("test", "Admin", true, 2, 5, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task List_UnknownRole_ReturnsInvalidRole()
    {
        roleService.Setup(service => service.RoleNameExistsAsync("Missing", null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await new ListUsersQueryHandler(accountService.Object, roleService.Object).HandleAsync(
            new ListUsersQuery(null, "Missing", null, 1, 10), CancellationToken.None);

        Assert.Equal(ErrorKind.Validation, result.Kind);
        Assert.Equal(ErrorCodes.InvalidRole, result.Code);
        accountService.Verify(
            service => service.ListUsersAsync(
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
