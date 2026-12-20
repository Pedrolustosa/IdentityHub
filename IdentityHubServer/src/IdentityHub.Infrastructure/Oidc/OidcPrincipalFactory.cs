using System.Collections.Immutable;
using System.Security.Claims;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Identity;
using IdentityHub.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityHub.Infrastructure.Oidc;

public class OidcPrincipalFactory(UserManager<ApplicationUser> users)
{
    public const string SecurityStampClaim = "ih_security_stamp";

    public async Task<ApplicationUser?> FindActiveUserAsync(string? userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var user = await users.FindByIdAsync(userId);

        if (user is null || user.LockoutEnd == IdentityService.DeactivatedUntil || await users.IsLockedOutAsync(user))
        {
            return null;
        }

        return user;
    }

    public async Task<ClaimsIdentity> CreateIdentityAsync(
        ApplicationUser user, IEnumerable<string> scopes, DateTimeOffset authTime)
    {
        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);

        identity.SetClaim(Claims.Subject, user.Id);
        identity.SetClaim(Claims.AuthenticationTime, authTime.ToUnixTimeSeconds());
        identity.SetClaim(SecurityStampClaim, user.SecurityStamp);
        identity.SetScopes(scopes);

        await ApplyProfileAsync(identity, user);

        return identity;
    }

    public async Task ApplyProfileAsync(ClaimsIdentity identity, ApplicationUser user)
    {
        var scopes = identity.GetScopes();

        identity.SetClaim(Claims.Name, scopes.Contains(OidcScopes.Profile) ? user.FullName : null);
        identity.SetClaim(Claims.Email, scopes.Contains(OidcScopes.Email) ? user.Email : null);
        identity.SetClaim(Claims.EmailVerified, scopes.Contains(OidcScopes.Email) ? user.EmailConfirmed : null);
        identity.SetClaims(Claims.Role, scopes.Contains(OidcScopes.Roles) ? await GetRolesAsync(user) : []);
        identity.SetDestinations(GetDestinations);
    }

    public async Task<ImmutableArray<string>> GetRolesAsync(ApplicationUser user) =>
        [.. (await users.GetRolesAsync(user)).Order(StringComparer.Ordinal)];

    private static IEnumerable<string> GetDestinations(Claim claim) => claim.Type switch
    {
        Claims.Subject or Claims.AuthenticationTime or Claims.Name or Claims.Email or Claims.EmailVerified or Claims.Role =>
            [Destinations.AccessToken, Destinations.IdentityToken],
        _ => []
    };
}
