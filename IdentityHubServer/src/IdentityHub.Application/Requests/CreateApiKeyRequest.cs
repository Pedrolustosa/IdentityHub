using System.ComponentModel.DataAnnotations;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Requests;

public record CreateApiKeyRequest(
    [Required, StringLength(80, MinimumLength = 3)] string Name,
    [EnumDataType(typeof(ApiKeyScope))] ApiKeyScope Scope = ApiKeyScope.ReadOnly,
    [Range(1, 365)] int? ExpiresInDays = null);
