using System.Globalization;
using System.Text;

namespace IdentityHub.Application.Common;

public static class SearchText
{
    public static string Normalize(string value)
    {
        var cleaned = UnicodeText.Sanitize(value);

        try
        {
            var letters = cleaned.Normalize(NormalizationForm.FormD)
                .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark);

            return string.Concat(letters).Normalize(NormalizationForm.FormC).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return cleaned.ToLowerInvariant();
        }
    }
}
