using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;

namespace IdentityHub.Application.Features.Users.Handler;

public class UpdateProfileCommandHandler(IIdentityService identity) : ICommandHandler<UpdateProfileCommand, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.NewPassword))
        {
            if (string.IsNullOrWhiteSpace(command.CurrentPassword))
            {
                return Result<UserDto>.Failure(ErrorKind.Validation, "Current password is required to change the password.");
            }

            var changed = await identity.ChangePasswordAsync(command.UserId, command.CurrentPassword, command.NewPassword);

            if (!changed.IsSuccess)
            {
                return Result<UserDto>.Failure(changed.Kind!.Value, changed.Error!);
            }
        }

        return await identity.UpdateProfileAsync(command.UserId, command.FullName, command.PhoneNumber);
    }
}
