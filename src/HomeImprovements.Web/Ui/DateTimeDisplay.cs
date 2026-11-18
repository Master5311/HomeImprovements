using System.Globalization;
using HomeImprovements.Web.Services;

namespace HomeImprovements.Web.Ui;

/// <summary>Shows stored UTC times in the household's time zone, formatted the Czech way.</summary>
public static class DateTimeDisplay
{
    private static readonly CultureInfo Czech = new("cs-CZ");

    /// <summary>The day after "na" in Czech: "na středu", "na neděli". Indexed by <see cref="DayOfWeek"/> (Sunday = 0).</summary>
    private static readonly string[] DayAfterNa = ["neděli", "pondělí", "úterý", "středu", "čtvrtek", "pátek", "sobotu"];

    /// <summary>Converts a UTC value to local time. Kind is ignored: the value is always treated as UTC.</summary>
    public static DateTime ToLocal(DateTime utc, string timeZoneId = AppSettings.DefaultTimeZoneId)
    {
        var zone = TimeZones.Find(timeZoneId);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
    }

    /// <summary>"17. 11. 2026"</summary>
    public static string FormatDate(DateTime utc, string timeZoneId = AppSettings.DefaultTimeZoneId)
        => ToLocal(utc, timeZoneId).ToString("d. M. yyyy", Czech);

    /// <summary>"16. 11. 2026 9:30" in local time.</summary>
    public static string FormatDateTime(DateTime utc, string timeZoneId = AppSettings.DefaultTimeZoneId)
        => ToLocal(utc, timeZoneId).ToString("d. M. yyyy H:mm", Czech);

    /// <summary>Short weekday, capitalised: "Po", "Út", "St"...</summary>
    public static string ShortDayName(DateOnly day)
    {
        var name = Czech.DateTimeFormat.AbbreviatedDayNames[(int)day.DayOfWeek];
        return char.ToUpper(name[0], Czech) + name[1..];
    }

    /// <summary>Label of a day chip: "Dnes", "Včera", otherwise "Po 16. 11.".</summary>
    public static string DayChipLabel(DateOnly day, DateOnly today)
    {
        if (day == today)
        {
            return "Dnes";
        }

        return day == today.AddDays(-1) ? "Včera" : $"{ShortDayName(day)} {day.Day}. {day.Month}.";
    }

    /// <summary>Full name for screen readers: "pondělí 16. listopadu".</summary>
    public static string LongDay(DateOnly day) => day.ToString("dddd d. MMMM", Czech);

    /// <summary>For a sentence like "Zaznamenáno na středu 18. 11.": the day with the right Czech ending.</summary>
    public static string DayAfterNaPhrase(DateOnly day) => $"{DayAfterNa[(int)day.DayOfWeek]} {day.Day}. {day.Month}.";

    /// <summary>"16. 11. – 22. 11. 2026". Both years are shown when the week spans New Year: "29. 12. 2025 – 4. 1. 2026".</summary>
    public static string FormatWeekRange(Services.WeekRange week)
    {
        var start = week.StartDate;
        var end = week.EndDate;

        return start.Year == end.Year
            ? $"{start.Day}. {start.Month}. – {end.Day}. {end.Month}. {end.Year}"
            : $"{start.Day}. {start.Month}. {start.Year} – {end.Day}. {end.Month}. {end.Year}";
    }

    /// <summary>"dnes 14:32", "včera 09:10", otherwise "po 17. 11. 14:32".</summary>
    public static string FormatWhen(DateTime completedUtc, DateTimeOffset now, string timeZoneId = AppSettings.DefaultTimeZoneId)
    {
        var local = ToLocal(completedUtc, timeZoneId);
        var today = Services.WeekCalculator.LocalDate(now, timeZoneId);
        var day = DateOnly.FromDateTime(local);
        var time = local.ToString("H:mm", Czech);

        if (day == today)
        {
            return $"dnes {time}";
        }

        return day == today.AddDays(-1)
            ? $"včera {time}"
            : $"{ShortDayName(day).ToLower(Czech)} {day.Day}. {day.Month}. {time}";
    }
}
