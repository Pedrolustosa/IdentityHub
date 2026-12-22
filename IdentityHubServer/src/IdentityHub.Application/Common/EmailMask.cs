namespace IdentityHub.Application.Common;

public static class EmailMask
{
    public const string Hidden = "***";
    public const int MaxLength = 254;
    private const int MaxLocalLength = 64;
    private const int MaxDomainLength = 253;
    private const int MaxLabelLength = 63;
    private const string LocalSymbols = "!#$%&'*+/=?^_`{|}~.-";

    public static string Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > MaxLength)
        {
            return Hidden;
        }

        var at = email.IndexOf('@');

        if (at <= 0 || at != email.LastIndexOf('@'))
        {
            return Hidden;
        }

        var local = email.AsSpan(0, at);
        var domain = email.AsSpan(at + 1);

        return IsLocalPart(local) && IsDomain(domain) ? $"{local[0]}{Hidden}@{domain}" : Hidden;
    }

    private static bool IsLocalPart(ReadOnlySpan<char> local)
    {
        if (local.Length > MaxLocalLength)
        {
            return false;
        }

        foreach (var character in local)
        {
            if (!char.IsAsciiLetterOrDigit(character) && !LocalSymbols.Contains(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDomain(ReadOnlySpan<char> domain)
    {
        if (domain.Length is 0 or > MaxDomainLength)
        {
            return false;
        }

        var labels = 0;
        var topLevelHasLetter = false;

        foreach (var range in domain.Split('.'))
        {
            var label = domain[range];

            if (label.Length is 0 or > MaxLabelLength || label[0] == '-' || label[^1] == '-')
            {
                return false;
            }

            topLevelHasLetter = false;

            foreach (var character in label)
            {
                if (!char.IsAsciiLetterOrDigit(character) && character != '-')
                {
                    return false;
                }

                topLevelHasLetter |= char.IsAsciiLetter(character);
            }

            labels++;
        }

        return labels >= 2 && topLevelHasLetter;
    }
}
