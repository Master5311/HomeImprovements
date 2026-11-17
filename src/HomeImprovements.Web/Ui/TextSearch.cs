using System.Globalization;

namespace HomeImprovements.Web.Ui;

/// <summary>Searching in lists the way people type: any case, and with or without Czech diacritics.</summary>
public static class TextSearch
{
    // Not the Czech culture on purpose: there ř, č, š and ž are letters of their own, so "vareni" would not
    // find "Vaření". The invariant rules treat every one of them as a letter with a mark, which is what is wanted.
    private static readonly CompareInfo Rules = CultureInfo.InvariantCulture.CompareInfo;

    private const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>True when <paramref name="text"/> contains <paramref name="term"/>. An empty term matches everything.</summary>
    public static bool Contains(string? text, string? term)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return true;
        }

        return text is not null && Rules.IndexOf(text, term.Trim(), Options) >= 0;
    }
}
