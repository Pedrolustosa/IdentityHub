using IdentityHub.Application.Dtos;

namespace IdentityHub.Application.Responses;

public record CreateApiKeyResponse(ApiKeyDto ApiKey, string Key);
