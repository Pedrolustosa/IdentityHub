namespace IdentityHub.Api.OpenApi;

public static class OpenApiTags
{
    private static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["Access"] = "Access simulator",
        ["AccessRequests"] = "Temporary access",
        ["AdminDashboard"] = "Admin dashboard",
        ["AdminOperations"] = "Admin operations",
        ["ApiKeys"] = "API keys",
        ["Assistant"] = "AI assistant",
        ["AuditLogs"] = "Audit log",
        ["Auth"] = "Authentication",
        ["OidcClients"] = "OIDC clients",
        ["OidcConsent"] = "OIDC consent",
        ["OidcKeys"] = "OIDC keys",
        ["OidcSession"] = "OIDC session",
        ["Permissions"] = "Permissions",
        ["Roles"] = "Roles",
        ["Sessions"] = "Sessions",
        ["TwoFactor"] = "Two-factor authentication",
        ["Users"] = "Users"
    };

    public static string For(string? controller) =>
        controller is not null && Names.TryGetValue(controller, out var name) ? name : controller ?? "Other";

    public static string OperationId(string? controller, string? action) => $"{controller}_{action}";
}
