using System.Text;

namespace IdentityHub.Application.Common;

public static class UnicodeText
{
    public static bool IsWellFormed(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            int codePoint;

            if (char.IsHighSurrogate(current))
            {
                if (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1]))
                {
                    return false;
                }

                codePoint = char.ConvertToUtf32(current, value[index + 1]);
                index++;
            }
            else if (char.IsLowSurrogate(current))
            {
                return false;
            }
            else
            {
                codePoint = current;
            }

            if (!IsAllowed(codePoint))
            {
                return false;
            }
        }

        return true;
    }

    public static string Sanitize(string value)
    {
        if (IsWellFormed(value))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);

        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];

            if (char.IsHighSurrogate(current))
            {
                if (index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                {
                    var codePoint = char.ConvertToUtf32(current, value[index + 1]);
                    var low = value[index + 1];
                    index++;

                    if (IsAllowed(codePoint))
                    {
                        builder.Append(current).Append(low);
                    }
                }

                continue;
            }

            if (char.IsLowSurrogate(current))
            {
                continue;
            }

            if (IsAllowed(current))
            {
                builder.Append(current);
            }
        }

        return builder.ToString();
    }

    private static bool IsAllowed(int codePoint)
    {
        if (codePoint is 0x09 or 0x0A or 0x0D)
        {
            return true;
        }

        if (codePoint < 0x20 || (codePoint >= 0x7F && codePoint <= 0x9F))
        {
            return false;
        }

        if (codePoint >= 0xFDD0 && codePoint <= 0xFDEF)
        {
            return false;
        }

        return (codePoint & 0xFFFF) is not (0xFFFE or 0xFFFF);
    }
}
