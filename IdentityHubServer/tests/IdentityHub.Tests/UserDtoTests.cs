using IdentityHub.Application.Dtos;

namespace IdentityHub.Tests;

public class UserDtoTests
{
    [Fact]
    public void UserDto_ExposesAvatarFlagsButNotFileName()
    {
        var properties = typeof(UserDto).GetProperties().Select(property => property.Name).ToList();

        Assert.Contains(nameof(UserDto.HasAvatar), properties);
        Assert.Contains(nameof(UserDto.AvatarVersion), properties);
        Assert.DoesNotContain("AvatarFileName", properties);
    }
}
