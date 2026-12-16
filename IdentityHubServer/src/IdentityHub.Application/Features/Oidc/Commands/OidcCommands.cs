using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Enums;

namespace IdentityHub.Application.Features.Oidc.Commands;

public record CreateClientCommand(
    string ClientId,
    string DisplayName,
    OidcClientType Type,
    OidcConsentType ConsentType,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string>? PostLogoutRedirectUris,
    IReadOnlyList<string>? AllowedScopes,
    string ActorUserId,
    string? UserAgent,
    string? IpAddress);

public record UpdateClientCommand(
    string Id,
    string DisplayName,
    OidcConsentType ConsentType,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string>? PostLogoutRedirectUris,
    IReadOnlyList<string>? AllowedScopes,
    string ActorUserId,
    string? UserAgent,
    string? IpAddress);

public record DeleteClientCommand(string Id, string ActorUserId, string? UserAgent, string? IpAddress);

public record RotateClientSecretCommand(string Id, string ActorUserId, string? UserAgent, string? IpAddress);

public record RotateOidcKeysCommand(string? ActorUserId, string? UserAgent, string? IpAddress);

public record GrantConsentCommand(
    string UserId, string ClientId, IReadOnlyList<string> Scopes, string? UserAgent, string? IpAddress);

public record DenyConsentCommand(AuthorizeRequestDto Request, string UserId, string? UserAgent, string? IpAddress);

public record RevokeAuthorizationCommand(string UserId, string AuthorizationId, string? UserAgent, string? IpAddress);
