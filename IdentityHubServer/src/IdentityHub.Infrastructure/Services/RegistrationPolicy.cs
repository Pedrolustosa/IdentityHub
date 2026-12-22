using IdentityHub.Application.Abstractions;
using IdentityHub.Domain.Constants;
using IdentityHub.Infrastructure.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace IdentityHub.Infrastructure.Services;

public class RegistrationPolicy(IOptions<RegistrationSettings> options, IHostEnvironment environment) : IRegistrationPolicy
{
    public bool PublicEnabled { get; } = options.Value.PublicEnabled ?? environment.IsDevelopment();

    public IReadOnlyList<string> SelfAssignableRoles { get; } = Resolve(options.Value.SelfAssignableRoles);

    public bool RequireEmailConfirmation { get; } = options.Value.RequireEmailConfirmation;

    private static IReadOnlyList<string> Resolve(IEnumerable<string> configured)
    {
        var roles = configured
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return roles.Count > 0 ? roles : [Roles.User];
    }
}
