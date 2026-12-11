namespace IdentityHub.Application.Common;

public static class RedirectUriValidator
{
    public static bool IsValid(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || uri != uri.Trim() || uri.Contains('*') || uri.Contains('#'))
        {
            return false;
        }

        if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || !string.IsNullOrEmpty(parsed.UserInfo))
        {
            return false;
        }

        if (parsed.Scheme == Uri.UriSchemeHttps)
        {
            return !string.IsNullOrEmpty(parsed.Host);
        }

        return parsed.Scheme == Uri.UriSchemeHttp && parsed.Host is "localhost" or "127.0.0.1";
    }

    public static bool IsValidList(IReadOnlyCollection<string>? uris, int min, int max)
    {
        var list = uris ?? [];

        return list.Count >= min
            && list.Count <= max
            && list.All(IsValid)
            && list.Distinct(StringComparer.Ordinal).Count() == list.Count;
    }
}
