using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Common;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;

namespace IdentityHub.Application.Features.Oidc;

public static class OidcRules
{
    public const int MaxRedirectUris = 10;
    public const string S256 = "S256";

    public static Result<OidcClientData> ValidateClient(
        string clientId,
        string displayName,
        Domain.Enums.OidcClientType type,
        Domain.Enums.OidcConsentType consentType,
        IReadOnlyList<string>? redirectUris,
        IReadOnlyList<string>? postLogoutRedirectUris,
        IReadOnlyList<string>? allowedScopes)
    {
        var name = displayName.Trim();

        if (name.Length is < 3 or > 80)
        {
            return Result<OidcClientData>.Failure(ErrorKind.Validation, "The display name must have between 3 and 80 characters.", ErrorCodes.InvalidDisplayName);
        }

        if (!RedirectUriValidator.IsValidList(redirectUris, 1, MaxRedirectUris)
            || !RedirectUriValidator.IsValidList(postLogoutRedirectUris, 0, MaxRedirectUris))
        {
            return Result<OidcClientData>.Failure(
                ErrorKind.Validation,
                "Redirect URIs must be absolute, without fragments or wildcards, use https (http only for localhost) and be unique.",
                ErrorCodes.InvalidRedirectUri);
        }

        if ((allowedScopes ?? []).Any(scope => !OidcScopes.IsKnown(scope)))
        {
            return Result<OidcClientData>.Failure(ErrorKind.Validation, "One or more scopes are not supported.", ErrorCodes.InvalidScope);
        }

        return Result<OidcClientData>.Success(new OidcClientData(
            clientId,
            name,
            type,
            consentType,
            redirectUris!.ToList(),
            (postLogoutRedirectUris ?? []).ToList(),
            OidcScopeCatalog.Normalize(allowedScopes, includeOpenId: true)));
    }

    public static async Task<Result<OidcClientDto>> ValidateRedirectAsync(
        IOidcClientService clients, AuthorizeRequestDto request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.ClientId) || string.IsNullOrEmpty(request.RedirectUri))
        {
            return InvalidRequest<OidcClientDto>();
        }

        var client = await clients.FindByClientIdAsync(request.ClientId, cancellationToken);

        return client is null || !client.RedirectUris.Contains(request.RedirectUri, StringComparer.Ordinal)
            ? InvalidRequest<OidcClientDto>()
            : Result<OidcClientDto>.Success(client);
    }

    public static async Task<Result<(OidcClientDto Client, IReadOnlyList<string> Scopes)>> ValidateAuthorizeAsync(
        IOidcClientService clients, AuthorizeRequestDto request, CancellationToken cancellationToken)
    {
        var redirect = await ValidateRedirectAsync(clients, request, cancellationToken);

        if (!redirect.IsSuccess)
        {
            return InvalidRequest<(OidcClientDto, IReadOnlyList<string>)>();
        }

        var client = redirect.Value!;
        var scopes = OidcScopeCatalog.Parse(request.Scope);

        var valid = request.ResponseType == "code"
            && !string.IsNullOrEmpty(request.CodeChallenge)
            && request.CodeChallengeMethod == S256
            && scopes.Count > 0
            && scopes.All(scope => client.AllowedScopes.Contains(scope, StringComparer.Ordinal));

        return valid
            ? Result<(OidcClientDto, IReadOnlyList<string>)>.Success((client, OidcScopeCatalog.Normalize(scopes, includeOpenId: false)))
            : InvalidRequest<(OidcClientDto, IReadOnlyList<string>)>();
    }

    public static bool HasPrompt(AuthorizeRequestDto request, string value) =>
        (request.Prompt ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(value, StringComparer.Ordinal);

    public static Result<T> ClientNotFound<T>() =>
        Result<T>.Failure(ErrorKind.NotFound, "OIDC client not found.", ErrorCodes.OidcClientNotFound);

    private static Result<T> InvalidRequest<T>() =>
        Result<T>.Failure(ErrorKind.Validation, "The authorization request is invalid.", ErrorCodes.OidcInvalidRequest);
}
