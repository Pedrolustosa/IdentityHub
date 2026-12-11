namespace IdentityHub.Application.Dtos;

public record ScenarioChangeResultDto(
    string Type, string? UserId, string? RoleName, string? Permission, string Status, string? Code);
