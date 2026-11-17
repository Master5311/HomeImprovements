using System.Globalization;

namespace HomeImprovements.Web.Ui;

public enum WeekAddressState
{
    /// <summary>Neither part is in the address: the current week.</summary>
    Absent,

    /// <summary>Both parts are whole numbers (they may still not be a real or an allowed week).</summary>
    Valid,

    /// <summary>One part is missing or something is not a plain whole number.</summary>
    Invalid,
}

/// <summary>
/// Reads the week from the address of the overview (<c>?rok=2026&amp;tyden=46</c>).
/// Blazor can bind query values to numbers itself, but it throws on text like "abc", and a broken bookmark
/// must not crash the page. So the parts are read as text and parsed here.
/// </summary>
public static class WeekAddress
{
    public static WeekAddressState Read(string? year, string? week, out int isoYear, out int isoWeek)
    {
        isoYear = 0;
        isoWeek = 0;

        var hasYear = !string.IsNullOrWhiteSpace(year);
        var hasWeek = !string.IsNullOrWhiteSpace(week);

        if (!hasYear && !hasWeek)
        {
            return WeekAddressState.Absent;
        }

        // NumberStyles.None: digits only, so no sign, spaces, thousands separators or other scripts' digits.
        return hasYear && hasWeek
            && int.TryParse(year!.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out isoYear)
            && int.TryParse(week!.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out isoWeek)
                ? WeekAddressState.Valid
                : WeekAddressState.Invalid;
    }
}
