using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class UpdateProfileCommandHandler(
    IIdentityService identity,
    ITokenVersionService versions,
    ISessionInvalidator sessions,
    IAuditedTransaction transaction)
    : ICommandHandler<UpdateProfileCommand, UserDto>
{
    public async Task<Result<UserDto>> HandleAsync(UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        var result = await transaction.ExecuteAsync(
            token => ExecuteAsync(command, token),
            updated => new AuditEntry(
                AuditAction.ProfileUpdated, updated.User.Id, updated.User.Email, null, null,
                command.IpAddress, command.UserAgent, updated.ChangedFields, true),
            cancellationToken);

        if (result.IsSuccess && !string.IsNullOrWhiteSpace(command.NewPassword))
        {
            sessions.InvalidateUser(command.UserId);
        }

        return result.IsSuccess
            ? Result<UserDto>.Success(result.Value.User)
            : Result<UserDto>.Failure(result.Kind!.Value, result.Error!, result.Code);
    }

    private async Task<Result<(UserDto User, string? ChangedFields)>> ExecuteAsync(
        UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        var passwordChanged = false;

        if (!string.IsNullOrWhiteSpace(command.NewPassword))
        {
            if (string.IsNullOrWhiteSpace(command.CurrentPassword))
            {
                return Result<(UserDto, string?)>.Failure(
                    ErrorKind.Validation, "Current password is required to change the password.");
            }

            var changed = await identity.ChangePasswordAsync(command.UserId, command.CurrentPassword, command.NewPassword);

            if (!changed.IsSuccess)
            {
                return Result<(UserDto, string?)>.Failure(changed.Kind!.Value, changed.Error!);
            }

            await versions.IncrementForUserAsync(command.UserId, cancellationToken);
            passwordChanged = true;
        }

        var before = await identity.FindByIdAsync(command.UserId);
        var result = await identity.UpdateProfileAsync(command.UserId, command.FullName, command.PhoneNumber);

        return result.IsSuccess
            ? Result<(UserDto, string?)>.Success((result.Value!, ChangedFields(before, result.Value!, passwordChanged)))
            : Result<(UserDto, string?)>.Failure(result.Kind!.Value, result.Error!, result.Code);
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
