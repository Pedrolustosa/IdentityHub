namespace IdentityHub.Application.Common;

public static class SessionIdExtensions
{
    private const int ShortIdLength = 8;

    public static string ToShortId(this Guid sessionId)
    {
        return sessionId.ToString("N")[..ShortIdLength];
    }
}
