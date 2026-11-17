using System.Globalization;

namespace HomeImprovements.Web.Ui;

/// <summary>Initials and a stable blue shade for a user's avatar.</summary>
public static class UserAvatarHelper
{
    /// <summary>Dark enough for white text (WCAG AA), all in the blue family.</summary>
    private static readonly string[] BluePalette =
    [
        "#0D47A1", "#1565C0", "#1976D2", "#0277BD", "#01579B", "#283593",
    ];

    /// <summary>
    /// "Jana Nováková" → "JN", "Ema" → "EM", empty → "?".
    /// Works on text elements, so accented letters and emoji aren't split.
    /// </summary>
    public static string GetInitials(string? displayName)
    {
        var words = (displayName ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (words.Length == 0)
        {
            return "?";
        }

        string initials;
        if (words.Length >= 2)
        {
            initials = FirstElement(words[0]) + FirstElement(words[^1]);
        }
        else
        {
            var first = FirstElement(words[0]);
            var rest = words[0][first.Length..];
            initials = first + (rest.Length > 0 ? FirstElement(rest) : string.Empty);
        }

        return initials.ToUpper(CultureInfo.CurrentCulture);
    }

    /// <summary>Always returns the same colour for the same id (string.GetHashCode isn't stable between runs).</summary>
    public static string GetColor(string? userId)
    {
        var hash = 2166136261u; // FNV-1a
        foreach (var c in userId ?? string.Empty)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return BluePalette[hash % (uint)BluePalette.Length];
    }

    private static string FirstElement(string text) =>
        text.Length == 0 ? string.Empty : text.Substring(0, StringInfo.GetNextTextElementLength(text));
}
