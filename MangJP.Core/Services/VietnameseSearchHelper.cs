using System.Globalization;
using System.Text;

namespace MangJP.Core.Services;

public static class VietnameseSearchHelper
{
    public static string RemoveDiacritics(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (char c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c switch
                {
                    'đ' => 'd',
                    'Đ' => 'D',
                    _ => c
                });
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    public static bool MatchesQuery(string query, params string?[] fields)
    {
        if (string.IsNullOrWhiteSpace(query))
            return true;

        string q = RemoveDiacritics(query.Trim());
        foreach (var field in fields)
        {
            if (string.IsNullOrWhiteSpace(field))
                continue;
            if (field.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;
            if (RemoveDiacritics(field).Contains(q, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
