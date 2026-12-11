using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class UpdateProfileCommandHandler(IIdentityService identity, IAuditService audit)
    : ICommandHandler<UpdateProfileCommand, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        var passwordChanged = false;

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

            passwordChanged = true;
        }

        var before = await identity.FindByIdAsync(command.UserId);
        var result = await identity.UpdateProfileAsync(command.UserId, command.FullName, command.PhoneNumber);

        if (result.IsSuccess)
        {
            var user = result.Value!;

            await audit.TryRecordAsync(
                new AuditEntry(
                    AuditAction.ProfileUpdated, user.Id, user.Email, null, null,
                    command.IpAddress, command.UserAgent, ChangedFields(before, user, passwordChanged), true),
                cancellationToken);
        }

        return result;
    }

    private static string? ChangedFields(UserDto? before, UserDto after, bool passwordChanged)
    {
        var fields = new List<string>();

        if (before is null || before.FullName != after.FullName)
        {
            fields.Add("fullName");
        }

        if (before is null || (before.PhoneNumber ?? string.Empty) != (after.PhoneNumber ?? string.Empty))
        {
            fields.Add("phoneNumber");
        }

        if (passwordChanged)
        {
            fields.Add("password");
        }

        return fields.Count == 0 ? null : string.Join(", ", fields);
    }
}
