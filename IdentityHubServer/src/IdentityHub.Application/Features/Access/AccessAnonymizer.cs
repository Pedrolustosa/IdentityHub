using System.Text.RegularExpressions;
using IdentityHub.Application.Common.Access;

namespace IdentityHub.Application.Features.Access;

public sealed partial class AccessAnonymizer
{
    public const string UnknownUser = "unknown_user";

    private readonly Dictionary<string, string> labelsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> namesByLabel = new(StringComparer.Ordinal);

    public string Label(AccessUser user)
    {
        if (labelsById.TryGetValue(user.Id, out var existing))
        {
            return existing;
        }

        var label = $"user_{labelsById.Count + 1}";
        labelsById[user.Id] = label;
        namesByLabel[label] = user.FullName;

        return label;
    }

    public string Label(AccessSnapshot snapshot, string? userId)
    {
        var user = snapshot.FindUser(userId);
        return user is null ? UnknownUser : Label(user);
    }

    public string Restore(string text)
    {
        return LabelPattern().Replace(text, match => namesByLabel.GetValueOrDefault(match.Value, match.Value));
    }

    [GeneratedRegex(@"\buser_\d+\b")]
    private static partial Regex LabelPattern();
}
