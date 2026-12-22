using IdentityHub.Application.Dtos;
using ApiKeyEntity = IdentityHub.Domain.Entities.ApiKey;

namespace IdentityHub.Application.Features.ApiKey;

public static class ApiKeyMapping
{
    public const int MaxActiveKeys = 10;
    public const int MaxExpiresInDays = ApiKeyEntity.MaxLifetimeDays;

    public static ApiKeyDto ToDto(this ApiKeyEntity apiKey, DateTime now) =>
        new(
            apiKey.Id,
            apiKey.Name,
            apiKey.Prefix,
            apiKey.Scope,
            AsUtc(apiKey.CreatedAt),
            AsUtc(apiKey.ExpiresAt),
            AsUtc(apiKey.LastUsedAt),
            apiKey.LastUsedIp,
            apiKey.GetStatus(now));

    private static DateTime AsUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? AsUtc(DateTime? value) => value is { } date ? AsUtc(date) : null;
}
