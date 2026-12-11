using System.Collections.Immutable;
using IdentityHub.Application.Abstractions;
using IdentityHub.Application.Dtos;
using IdentityHub.Domain.Constants;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityHub.Infrastructure.Oidc;

public class OidcConsentService(
    IOpenIddictApplicationManager applications,
    IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens,
    TimeProvider timeProvider) : IOidcConsentService
{
    public async Task<bool> HasPermanentAuthorizationAsync(
        string userId, string clientId, IReadOnlyCollection<string> scopes, CancellationToken cancellationToken)
    {
        var applicationId = await FindApplicationIdAsync(clientId, cancellationToken);

        if (applicationId is null)
        {
            return false;
        }

        await foreach (var _ in authorizations.FindAsync(
            userId, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, [.. scopes], cancellationToken))
        {
            return true;
        }

        return false;
    }

    public async Task GrantAsync(
        string userId, string clientId, IReadOnlyCollection<string> scopes, CancellationToken cancellationToken)
    {
        var applicationId = await FindApplicationIdAsync(clientId, cancellationToken)
            ?? throw new InvalidOperationException("The client does not exist.");

        await foreach (var existing in authorizations.FindAsync(
            userId, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, null, cancellationToken))
        {
            var current = new OpenIddictAuthorizationDescriptor();
            await authorizations.PopulateAsync(current, existing, cancellationToken);
            current.Scopes.UnionWith(scopes);
            await authorizations.UpdateAsync(existing, current, cancellationToken);
            return;
        }

        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = userId,
            Status = Statuses.Valid,
            Type = AuthorizationTypes.Permanent,
            CreationDate = timeProvider.GetUtcNow()
        };
        descriptor.Scopes.UnionWith(scopes);

        await authorizations.CreateAsync(descriptor, cancellationToken);
    }

    public async Task<IReadOnlyList<OidcAuthorizationDto>> ListForUserAsync(string userId, CancellationToken cancellationToken)
    {
        var result = new List<OidcAuthorizationDto>();
        var names = new Dictionary<string, (string ClientId, string Name)?>(StringComparer.Ordinal);

        await foreach (var authorization in authorizations.FindBySubjectAsync(userId, cancellationToken))
        {
            if (!await authorizations.HasStatusAsync(authorization, Statuses.Valid, cancellationToken)
                || !await authorizations.HasTypeAsync(authorization, AuthorizationTypes.Permanent, cancellationToken))
            {
                continue;
            }

            var dto = await MapAsync(authorization, names, cancellationToken);

            if (dto is not null)
            {
                result.Add(dto);
            }
        }

        return result.OrderByDescending(item => item.CreatedAt).ToList();
    }

    public async Task<OidcAuthorizationDto?> RevokeAsync(string userId, string authorizationId, CancellationToken cancellationToken)
    {
        var authorization = await authorizations.FindByIdAsync(authorizationId, cancellationToken);

        if (authorization is null
            || await authorizations.GetSubjectAsync(authorization, cancellationToken) != userId
            || !await authorizations.HasStatusAsync(authorization, Statuses.Valid, cancellationToken))
        {
            return null;
        }

        var dto = await MapAsync(authorization, new(StringComparer.Ordinal), cancellationToken);

        await tokens.RevokeByAuthorizationIdAsync(authorizationId, cancellationToken);
        await authorizations.TryRevokeAsync(authorization, cancellationToken);

        return dto;
    }

    private async Task<string?> FindApplicationIdAsync(string clientId, CancellationToken cancellationToken)
    {
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken);
        return application is null ? null : await applications.GetIdAsync(application, cancellationToken);
    }

    private async Task<OidcAuthorizationDto?> MapAsync(
        object authorization, Dictionary<string, (string ClientId, string Name)?> names, CancellationToken cancellationToken)
    {
        var applicationId = await authorizations.GetApplicationIdAsync(authorization, cancellationToken);

        if (applicationId is null)
        {
            return null;
        }

        if (!names.TryGetValue(applicationId, out var client))
        {
            var application = await applications.FindByIdAsync(applicationId, cancellationToken);
            client = application is null
                ? null
                : (await applications.GetClientIdAsync(application, cancellationToken) ?? string.Empty,
                    await applications.GetDisplayNameAsync(application, cancellationToken) ?? string.Empty);
            names[applicationId] = client;
        }

        if (client is not { } info)
        {
            return null;
        }

        var scopes = await authorizations.GetScopesAsync(authorization, cancellationToken);

        return new OidcAuthorizationDto(
            await authorizations.GetIdAsync(authorization, cancellationToken) ?? string.Empty,
            info.ClientId,
            info.Name,
            OidcScopes.All.Where(scopes.Contains).ToList(),
            await authorizations.GetCreationDateAsync(authorization, cancellationToken));
    }
}
