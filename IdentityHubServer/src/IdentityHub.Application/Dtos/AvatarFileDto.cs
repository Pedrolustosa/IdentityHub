namespace IdentityHub.Application.Dtos;

public record AvatarFileDto(Stream Content, string ContentType, long Version);
