using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Handler;
using IdentityHub.Application.Features.Users.Query;
using IdentityHub.Application.Responses;
using IdentityHub.Domain.Enums;
using Moq;

namespace IdentityHub.Tests;

public class ListUsersQueryHandlerTests
{
    private readonly Mock<IIdentityService> identity = new();

    [Fact]
    public async Task List_ForwardsFiltersAndPagination_AndReturnsPagedResponse()
    {
        var page = new PagedResponse<UserListItemDto>(
            [new UserListItemDto("user-1", "Test User", "test@identityhub.dev", null, ["Admin"], true)], 2, 5, 6, 2);

        identity.Setup(service => service.ListUsersAsync("test", "Admin", true, 2, 5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(page);

        var result = await new ListUsersQueryHandler(identity.Object).HandleAsync(
            new ListUsersQuery("test", UserRole.Admin, true, 2, 5), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Same(page, result.Value);
        identity.Verify(
            service => service.ListUsersAsync("test", "Admin", true, 2, 5, It.IsAny<CancellationToken>()), Times.Once);
    }
}
