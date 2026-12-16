using System.Globalization;
using System.Text;

namespace ScreenTime.Core.View;

/// <summary>
/// By App's search: which apps a typed query keeps. The same rule as the web
/// dashboard's <c>lib/app-search.ts</c>, so both By App pages find the same apps.
/// </summary>
/// <remarks>
/// An app answers to every name it has been known by: the shown name, the
/// name before a rename, and its key (exe-derived on the PC, the package on a
/// phone), so a renamed app is still found by what the system called it and
/// "whatsapp" finds com.whatsapp. Every word of the query must appear
/// somewhere, in any order, ignoring case and accents.
/// </remarks>
public static class AppSearch
{
    /// <summary>Lower case, accents stripped, so "cafe" finds "Café".</summary>
    public static string Fold(string s)
    {
        var decomposed = s.Normalize(NormalizationForm.FormKD);
        var b = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return b.ToString().ToLowerInvariant();
    }

    /// <summary>The words of a query, folded; empty when the query is only spaces.</summary>
    public static string[] Words(string? query) =>
        string.IsNullOrWhiteSpace(query) ? [] : Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>One string to search, built from every name the app answers to.</summary>
    public static string Text(params string?[] names) =>
        Fold(string.Join('\n', names.Where(n => !string.IsNullOrEmpty(n))));

    /// <summary>Does an app's search text hold every word of the query?</summary>
    public static bool Matches(string text, IReadOnlyList<string> words) =>
        words.All(w => text.Contains(w, StringComparison.Ordinal));
}
