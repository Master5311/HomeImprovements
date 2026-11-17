using System.Collections.Concurrent;
using System.Globalization;

namespace HomeImprovements.Web.Services;

/// <summary>
/// One week in the household's time zone: Monday 00:00 up to (not including) the next Monday 00:00.
/// The range is half-open, <c>[StartUtc, EndUtc)</c>, so an entry at exactly Monday 00:00 belongs to the new week.
/// A week is 168 hours long except around the daylight saving changes (167 or 169).
/// </summary>
public sealed record WeekRange(
    string TimeZoneId,
    DateOnly StartDate,
    DateTime StartUtc,
    DateTime EndUtc,
    int IsoYear,
    int IsoWeekNumber)
{
    /// <summary>The Sunday of this week.</summary>
    public DateOnly EndDate => StartDate.AddDays(6);

    /// <summary>The seven local dates, Monday first.</summary>
    public IEnumerable<DateOnly> Days => Enumerable.Range(0, 7).Select(StartDate.AddDays);

    public bool Contains(DateOnly localDate) => localDate >= StartDate && localDate <= EndDate;

    /// <summary>True when the stored UTC time falls in this week.</summary>
    public bool ContainsUtc(DateTime utc) => utc >= StartUtc && utc < EndUtc;
}

/// <summary>Weeks (Monday to Sunday, ISO numbering) in a time zone, correct across daylight saving changes.</summary>
public static class WeekCalculator
{
    private static readonly ConcurrentDictionary<string, TimeZoneInfo> Zones = new();

    /// <summary>The week that contains the given moment.</summary>
    public static WeekRange GetWeek(DateTimeOffset now, string timeZoneId) =>
        GetWeekOf(LocalDate(now, timeZoneId), timeZoneId);

    /// <summary>The week that contains the given local date.</summary>
    public static WeekRange GetWeekOf(DateOnly localDate, string timeZoneId)
    {
        var zone = Zone(timeZoneId);
        var monday = localDate.AddDays(-(((int)localDate.DayOfWeek + 6) % 7));
        var nextMonday = monday.AddDays(7);
        var mondayDateTime = monday.ToDateTime(TimeOnly.MinValue);

        return new WeekRange(
            timeZoneId,
            monday,
            LocalToUtc(mondayDateTime, zone),
            LocalToUtc(nextMonday.ToDateTime(TimeOnly.MinValue), zone),
            ISOWeek.GetYear(mondayDateTime),
            ISOWeek.GetWeekOfYear(mondayDateTime));
    }

    /// <summary>A week by its ISO year and number, e.g. 2026 and 47 (or 53 in a year that has one).</summary>
    public static WeekRange GetWeek(int isoYear, int isoWeek, string timeZoneId)
    {
        if (isoYear is < 1 or > 9998 || isoWeek < 1 || isoWeek > ISOWeek.GetWeeksInYear(isoYear))
        {
            throw new ArgumentOutOfRangeException(nameof(isoWeek), $"Rok {isoYear} nemá týden {isoWeek}.");
        }

        var monday = DateOnly.FromDateTime(ISOWeek.ToDateTime(isoYear, isoWeek, DayOfWeek.Monday));
        return GetWeekOf(monday, timeZoneId);
    }

    public static WeekRange Previous(WeekRange week) => GetWeekOf(week.StartDate.AddDays(-7), week.TimeZoneId);

    public static WeekRange Next(WeekRange week) => GetWeekOf(week.StartDate.AddDays(7), week.TimeZoneId);

    /// <summary>The local calendar date at the given moment.</summary>
    public static DateOnly LocalDate(DateTimeOffset moment, string timeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Zone(timeZoneId)).DateTime);

    /// <summary>The local date and time (Kind unspecified) at the given moment.</summary>
    public static DateTime LocalDateTime(DateTimeOffset moment, string timeZoneId) =>
        TimeZoneInfo.ConvertTime(moment, Zone(timeZoneId)).DateTime;

    /// <summary>
    /// Local wall-clock time to a UTC instant. A time that does not exist (the hour skipped when the clocks go forward)
    /// moves forward by an hour, and a time that happens twice (when they go back) means the first one.
    /// </summary>
    public static DateTime LocalToUtc(DateTime local, string timeZoneId) => LocalToUtc(local, Zone(timeZoneId));

    private static DateTime LocalToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);

        while (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        if (zone.IsAmbiguousTime(local))
        {
            // The larger offset is the summer-time reading, which is the earlier instant.
            var offset = zone.GetAmbiguousTimeOffsets(local).Max();
            return new DateTimeOffset(local, offset).UtcDateTime;
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    private static TimeZoneInfo Zone(string timeZoneId) =>
        Zones.GetOrAdd(timeZoneId, static id => TimeZoneInfo.FindSystemTimeZoneById(id));
}
