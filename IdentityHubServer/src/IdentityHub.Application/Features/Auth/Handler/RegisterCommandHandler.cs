using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Auth.Commands;

namespace IdentityHub.Application.Features.Auth.Handler;

public class RegisterCommandHandler(IIdentityService identity) : ICommandHandler<RegisterCommand, UserDto>
{
    public Task<Result<UserDto>> HandleAsync(RegisterCommand command, CancellationToken cancellationToken)
    {
        return identity.CreateUserAsync(
            command.FullName, command.Email, command.PhoneNumber, command.Password, command.Role.ToString());
    }
}
