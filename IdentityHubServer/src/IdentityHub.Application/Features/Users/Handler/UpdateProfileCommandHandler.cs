using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Commands;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Users.Handler;

public class UpdateProfileCommandHandler(
    IAccountService accountService,
    IProfileService profileService,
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

        return result.IsSuccess
            ? Result<UserDto>.Success(result.Value.User)
            : Result<UserDto>.Failure(result.Kind!.Value, result.Error!, result.Code!);
    }

    private async Task<Result<(UserDto User, string? ChangedFields)>> ExecuteAsync(
        UpdateProfileCommand command, CancellationToken cancellationToken)
    {
        var before = await accountService.FindByIdAsync(command.UserId);
        var result = await profileService.UpdateProfileAsync(command.UserId, command.FullName, command.PhoneNumber);

        return result.IsSuccess
            ? Result<(UserDto, string?)>.Success((result.Value!, ChangedFields(before, result.Value!)))
            : Result<(UserDto, string?)>.Failure(result.Kind!.Value, result.Error!, result.Code!);
    }

    private static string? ChangedFields(UserDto? before, UserDto after)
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

        return fields.Count == 0 ? null : string.Join(", ", fields);
    }
}
