using System.Globalization;

namespace HomeImprovements.Web.Ui;

/// <summary>Shows stored UTC times in the household's time zone, formatted the Czech way.</summary>
public static class DateTimeDisplay
{
    private static readonly CultureInfo Czech = new("cs-CZ");

    /// <summary>Converts a UTC value to local time. Kind is ignored: the value is always treated as UTC.</summary>
    public static DateTime ToLocal(DateTime utc, string timeZoneId = AppSettings.DefaultTimeZoneId)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
    }

    /// <summary>"17. 11. 2026"</summary>
    public static string FormatDate(DateTime utc, string timeZoneId = AppSettings.DefaultTimeZoneId)
        => ToLocal(utc, timeZoneId).ToString("d. M. yyyy", Czech);
}
