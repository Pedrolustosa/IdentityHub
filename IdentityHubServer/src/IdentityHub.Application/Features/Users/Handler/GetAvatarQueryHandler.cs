using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Application.Features.Users.Query;

namespace IdentityHub.Application.Features.Users.Handler;

public class GetAvatarQueryHandler(IProfileService profileService, IFileStorage storage)
    : IQueryHandler<GetAvatarQuery, AvatarFileDto>
{
    public async Task<Result<AvatarFileDto>> HandleAsync(GetAvatarQuery query, CancellationToken cancellationToken)
    {
        var avatar = await profileService.GetAvatarAsync(query.UserId);

        if (avatar is not { } stored)
        {
            return NotFound();
        }

        var contentType = AvatarValidator.ContentTypeFromFileName(stored.FileName);

        if (contentType is null)
        {
            return NotFound();
        }

        var content = await storage.OpenReadAsync(stored.FileName, cancellationToken);

        return content is null
            ? NotFound()
            : Result<AvatarFileDto>.Success(new AvatarFileDto(content, contentType, stored.UpdatedAt.Ticks));
    }

    private static Result<AvatarFileDto> NotFound() => Result<AvatarFileDto>.Failure(ErrorKind.NotFound, "Avatar not found.", ErrorCodes.AvatarNotFound);
}
