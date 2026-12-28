using IdentityHub.Api.Observability;
using IdentityHub.Application.Abstractions;
using IdentityHub.Infrastructure.Email;

namespace IdentityHub.Api.Configuration;

public static class StartupWarnings
{
    public const string RegistrationEnumerationOpen = "REGISTRATION_ENUMERATION_OPEN";
    public const string SmtpSecurityModePortMismatch = "SMTP_SECURITY_MODE_PORT_MISMATCH";
    public const string TelemetryInsecureEndpoint = "TELEMETRY_INSECURE_ENDPOINT";
    public const string PublicRoleHasPermissions = "PUBLIC_ROLE_HAS_PERMISSIONS";
    public const string RefreshCookieCrossSite = "REFRESH_COOKIE_CROSS_SITE";
    public const string AuditChainSealEnabled =
        "AUDIT_CHAIN_SEAL_ENABLED turn off Audit:Chain:SealExistingOnStartup after the first start";

    public static async Task<IReadOnlyList<(string Role, int Permissions)>> CollectPublicRolesAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var registration = scope.ServiceProvider.GetRequiredService<IRegistrationPolicy>();
        var permissions = scope.ServiceProvider.GetRequiredService<IPermissionService>();
        var found = new List<(string Role, int Permissions)>();

        foreach (var role in registration.SelfAssignableRoles)
        {
            var granted = await permissions.GetPermissionsAsync([role]);

            if (granted.Count > 0)
            {
                found.Add((role, granted.Count));
            }
        }

        return found;
    }

    public static IReadOnlyList<string> Collect(IConfiguration configuration, bool isDevelopment)
    {
        var warnings = new List<string>();

        if (isDevelopment)
        {
            return warnings;
        }

        var telemetry = TelemetrySettings.Read(configuration, new List<string>());

        if (telemetry.Enabled && telemetry.UsesInsecureRemoteEndpoint && telemetry.AllowInsecureEndpoint)
        {
            warnings.Add(TelemetryInsecureEndpoint);
        }

        if (StartupSecurityValidator.AllowsCrossSiteRefreshCookie(configuration))
        {
            warnings.Add(RefreshCookieCrossSite);
        }

        if (configuration.GetValue(StartupSecurityValidator.SealExistingOnStartupKey, false))
        {
            warnings.Add(AuditChainSealEnabled);
        }

        if (!string.Equals(configuration["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            return warnings;
        }

        if (configuration.GetValue<bool?>("Registration:PublicEnabled") == true
            && !configuration.GetValue("Registration:RequireEmailConfirmation", false))
        {
            warnings.Add(RegistrationEnumerationOpen);
        }

        if (StartupSecurityValidator.TryParseSmtpSecurityMode(
                configuration[StartupSecurityValidator.SmtpSecurityModeKey], out var mode)
            && int.TryParse(configuration["Email:Port"], out var port)
            && SmtpSecurityResolver.IsPortMismatch(mode, port))
        {
            warnings.Add(SmtpSecurityModePortMismatch);
        }

        return warnings;
    }
}
