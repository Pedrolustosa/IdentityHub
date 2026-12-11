using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using OidcScopes = IdentityHub.Domain.Constants.OidcScopes;
using IdentityHub.Domain.Enums;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityHub.Infrastructure.Oidc;

public class OidcClientService(
    IOpenIddictApplicationManager applications,
    IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens,
    IOptions<OidcSettings> settings) : IOidcClientService
{
    public string Issuer => settings.Value.Issuer;

    public async Task<IReadOnlyList<OidcClientDto>> ListAsync(CancellationToken cancellationToken)
    {
        var clients = new List<OidcClientDto>();

        await foreach (var application in applications.ListAsync(null, null, cancellationToken))
        {
            clients.Add(await MapAsync(application, cancellationToken));
        }

        return clients.OrderBy(client => client.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<OidcClientDto?> GetAsync(string id, CancellationToken cancellationToken)
    {
        var application = await applications.FindByIdAsync(id, cancellationToken);
        return application is null ? null : await MapAsync(application, cancellationToken);
    }

    public async Task<OidcClientDto?> FindByClientIdAsync(string clientId, CancellationToken cancellationToken)
    {
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken);
        return application is null ? null : await MapAsync(application, cancellationToken);
    }

    public async Task<OidcClientDto> CreateAsync(OidcClientData data, string? secret, CancellationToken cancellationToken)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = data.ClientId,
            ClientType = data.Type == OidcClientType.Confidential ? ClientTypes.Confidential : ClientTypes.Public,
            ClientSecret = data.Type == OidcClientType.Confidential ? secret : null
        };

        Apply(descriptor, data);

        var application = await applications.CreateAsync(descriptor, cancellationToken);
        return await MapAsync(application, cancellationToken);
    }

    public async Task<OidcClientDto?> UpdateAsync(string id, OidcClientData data, CancellationToken cancellationToken)
    {
        var application = await applications.FindByIdAsync(id, cancellationToken);

        if (application is null)
        {
            return null;
        }

        var descriptor = new OpenIddictApplicationDescriptor();
        await applications.PopulateAsync(descriptor, application, cancellationToken);

        Apply(descriptor, data with
        {
            Type = descriptor.ClientType == ClientTypes.Confidential ? OidcClientType.Confidential : OidcClientType.Public
        });

        await applications.UpdateAsync(application, descriptor, cancellationToken);
        return await MapAsync(application, cancellationToken);
    }

    public async Task<bool> SetSecretAsync(string id, string secret, CancellationToken cancellationToken)
    {
        var application = await applications.FindByIdAsync(id, cancellationToken);

        if (application is null)
        {
            return false;
        }

        await applications.UpdateAsync(application, secret, cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        var application = await applications.FindByIdAsync(id, cancellationToken);

        if (application is null)
        {
            return false;
        }

        await tokens.RevokeByApplicationIdAsync(id, cancellationToken);
        await authorizations.RevokeByApplicationIdAsync(id, cancellationToken);
        await applications.DeleteAsync(application, cancellationToken);
        return true;
    }

    private static void Apply(OpenIddictApplicationDescriptor descriptor, OidcClientData data)
    {
        descriptor.DisplayName = data.DisplayName;
        descriptor.ConsentType = data.ConsentType == OidcConsentType.Implicit ? ConsentTypes.Implicit : ConsentTypes.Explicit;

        descriptor.RedirectUris.Clear();
        foreach (var uri in data.RedirectUris)
        {
            descriptor.RedirectUris.Add(new Uri(uri));
        }

        descriptor.PostLogoutRedirectUris.Clear();
        foreach (var uri in data.PostLogoutRedirectUris)
        {
            descriptor.PostLogoutRedirectUris.Add(new Uri(uri));
        }

        descriptor.Permissions.Clear();
        descriptor.Permissions.UnionWith(
        [
            Permissions.Endpoints.Authorization,
            Permissions.Endpoints.Token,
            Permissions.Endpoints.EndSession,
            Permissions.GrantTypes.AuthorizationCode,
            Permissions.ResponseTypes.Code
        ]);

        if (data.Type == OidcClientType.Confidential)
        {
            descriptor.Permissions.Add(Permissions.Endpoints.Introspection);
            descriptor.Permissions.Add(Permissions.Endpoints.Revocation);
        }

        foreach (var scope in data.AllowedScopes)
        {
            if (scope == OidcScopes.OfflineAccess)
            {
                descriptor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
            }
            else if (scope != OidcScopes.OpenId)
            {
                descriptor.Permissions.Add(Permissions.Prefixes.Scope + scope);
            }
        }

        descriptor.Requirements.Clear();
        descriptor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
    }

    private async Task<OidcClientDto> MapAsync(object application, CancellationToken cancellationToken)
    {
        var permissions = await applications.GetPermissionsAsync(application, cancellationToken);
        var scopes = new HashSet<string>(StringComparer.Ordinal) { OidcScopes.OpenId };

        foreach (var permission in permissions)
        {
            if (permission == Permissions.GrantTypes.RefreshToken)
            {
                scopes.Add(OidcScopes.OfflineAccess);
            }
            else if (permission.StartsWith(Permissions.Prefixes.Scope, StringComparison.Ordinal))
            {
                scopes.Add(permission[Permissions.Prefixes.Scope.Length..]);
            }
        }

        var clientType = await applications.GetClientTypeAsync(application, cancellationToken);
        var consentType = await applications.GetConsentTypeAsync(application, cancellationToken);

        return new OidcClientDto(
            await applications.GetIdAsync(application, cancellationToken) ?? string.Empty,
            await applications.GetClientIdAsync(application, cancellationToken) ?? string.Empty,
            await applications.GetDisplayNameAsync(application, cancellationToken) ?? string.Empty,
            clientType == ClientTypes.Confidential ? OidcClientType.Confidential : OidcClientType.Public,
            consentType == ConsentTypes.Implicit ? OidcConsentType.Implicit : OidcConsentType.Explicit,
            [.. await applications.GetRedirectUrisAsync(application, cancellationToken)],
            [.. await applications.GetPostLogoutRedirectUrisAsync(application, cancellationToken)],
            OidcScopes.All.Where(scopes.Contains).ToList());
    }
}
