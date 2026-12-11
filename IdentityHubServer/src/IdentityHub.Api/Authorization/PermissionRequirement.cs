using Microsoft.AspNetCore.Authorization;

namespace IdentityHub.Api.Authorization;

public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
