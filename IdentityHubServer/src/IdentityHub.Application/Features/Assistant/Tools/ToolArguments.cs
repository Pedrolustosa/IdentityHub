using System.Globalization;
using System.Text.Json;

namespace IdentityHub.Application.Features.Assistant.Tools;

public sealed class ToolArguments
{
    private readonly JsonElement input;

    public ToolArguments(JsonElement input, params string[] allowed)
    {
        if (input.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            this.input = default;
            return;
        }

        if (input.ValueKind != JsonValueKind.Object)
        {
            throw new ToolArgumentException("Input must be a JSON object.");
        }

        foreach (var property in input.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                throw new ToolArgumentException($"Unknown parameter '{property.Name}'.");
            }
        }

        this.input = input;
    }

    public string? GetString(string name, int maxLength)
    {
        if (!TryGet(name, out var value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw new ToolArgumentException($"'{name}' must be a string.");
        }

        var text = value.GetString()!.Trim();

        if (text.Length > maxLength)
        {
            throw new ToolArgumentException($"'{name}' must have at most {maxLength} characters.");
        }

        return text.Length == 0 ? null : text;
    }

    public string GetRequiredString(string name, int maxLength)
    {
        return GetString(name, maxLength) ?? throw new ToolArgumentException($"'{name}' is required.");
    }

    public bool? GetBool(string name)
    {
        if (!TryGet(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new ToolArgumentException($"'{name}' must be a boolean.")
        };
    }

    public int GetInt(string name, int defaultValue, int min, int max)
    {
        if (!TryGet(name, out var value))
        {
            return defaultValue;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
        {
            throw new ToolArgumentException($"'{name}' must be an integer.");
        }

        if (number < min || number > max)
        {
            throw new ToolArgumentException($"'{name}' must be between {min} and {max}.");
        }

        return number;
    }

    public string? GetChoice(string name, IReadOnlyList<string> choices)
    {
        var text = GetString(name, 64);

        if (text is null)
        {
            return null;
        }

        return choices.FirstOrDefault(choice => string.Equals(choice, text, StringComparison.OrdinalIgnoreCase))
            ?? throw new ToolArgumentException($"'{name}' must be one of: {string.Join(", ", choices)}.");
    }

    public TEnum? GetEnum<TEnum>(string name) where TEnum : struct, Enum
    {
        var choice = GetChoice(name, Enum.GetNames<TEnum>());
        return choice is null ? null : Enum.Parse<TEnum>(choice);
    }

    public DateTime? GetDateTime(string name)
    {
        var text = GetString(name, 40);

        if (text is null)
        {
            return null;
        }

        if (!DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var date))
        {
            throw new ToolArgumentException($"'{name}' must be an ISO 8601 date-time.");
        }

        return DateTime.SpecifyKind(date, DateTimeKind.Utc);
    }

    private bool TryGet(string name, out JsonElement value)
    {
        value = default;

        if (input.ValueKind != JsonValueKind.Object || !input.TryGetProperty(name, out value))
        {
            return false;
        }

        return value.ValueKind != JsonValueKind.Null;
    }
}
