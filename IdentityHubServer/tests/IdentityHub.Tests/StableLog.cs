using Microsoft.Extensions.Logging;

namespace IdentityHub.Tests;

internal static class StableLog
{
    public static CapturedLog Single(
        CapturingLoggerProvider logs, LogLevel level, string stableMessage, string exceptionType, string secret)
    {
        var entry = Assert.Single(logs.Logs, log => log.Message.StartsWith(stableMessage, StringComparison.Ordinal));

        Assert.Equal(level, entry.Level);
        Assert.Null(entry.Exception);
        Assert.Contains(exceptionType, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", entry.Message, StringComparison.Ordinal);

        return entry;
    }
}
