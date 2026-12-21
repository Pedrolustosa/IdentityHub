using IdentityHub.Api.Observability;
using IdentityHub.Infrastructure.Email;

namespace IdentityHub.Api.Configuration;

public static class StartupWarnings
{
    public const string RegistrationEnumerationOpen = "REGISTRATION_ENUMERATION_OPEN";
    public const string SmtpSecurityModePortMismatch = "SMTP_SECURITY_MODE_PORT_MISMATCH";
    public const string TelemetryInsecureEndpoint = "TELEMETRY_INSECURE_ENDPOINT";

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

        if (!string.Equals(configuration["Email:Provider"], "Smtp", StringComparison.OrdinalIgnoreCase))
        {
            return warnings;
        }

        if (!configuration.GetValue("Registration:RequireEmailConfirmation", false))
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
