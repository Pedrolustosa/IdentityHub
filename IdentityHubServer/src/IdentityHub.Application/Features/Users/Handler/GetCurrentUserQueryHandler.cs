using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Query;

namespace IdentityHub.Application.Features.Users.Handler;

public class GetCurrentUserQueryHandler(IAccountService accountService) : IQueryHandler<GetCurrentUserQuery, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(GetCurrentUserQuery query, CancellationToken cancellationToken)
    {
        var user = await accountService.FindByIdAsync(query.UserId);

        return user is null
            ? Result<UserDto>.Failure(ErrorKind.NotFound, "User not found.", ErrorCodes.UserNotFound)
            : Result<UserDto>.Success(user);
    }
}
