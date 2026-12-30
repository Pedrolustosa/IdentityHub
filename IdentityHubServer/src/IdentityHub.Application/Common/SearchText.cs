using System.Globalization;
using System.Text;

namespace IdentityHub.Application.Common;

public static class SearchText
{
    public static string Normalize(string value)
    {
        var letters = value.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark);

        return string.Concat(letters).Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }
}
