namespace IdentityHub.Infrastructure.Email;

public static class EmailMask
{
    public static string Mask(string? email)
    {
        var at = email?.LastIndexOf('@') ?? -1;

        return at > 0 ? $"{email![0]}***{email[at..]}" : "***";
    }
}
