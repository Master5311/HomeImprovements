using HomeImprovements.Web.Services;

namespace HomeImprovements.Tests.Services;

public class WeekCalculatorTests
{
    private const string Prague = "Europe/Prague";

    private static DateTimeOffset Utc(int y, int m, int d, int h = 0, int min = 0, int s = 0) =>
        new(y, m, d, h, min, s, TimeSpan.Zero);

    private static DateTime UtcTime(int y, int m, int d, int h = 0, int min = 0) =>
        new(y, m, d, h, min, 0, DateTimeKind.Utc);

    // ---- the week of a moment ----

    [Fact]
    public void ATuesdayInNovember_BelongsToThatMonday_UntilTheNextMonday_InPragueTime()
    {
        var week = WeekCalculator.GetWeek(Utc(2026, 11, 17, 8), Prague);

        Assert.Equal(new DateOnly(2026, 11, 16), week.StartDate);
        Assert.Equal(new DateOnly(2026, 11, 22), week.EndDate);
        Assert.Equal(UtcTime(2026, 11, 15, 23), week.StartUtc);  // Monday 00:00 in winter is 23:00 UTC the evening before
        Assert.Equal(UtcTime(2026, 11, 22, 23), week.EndUtc);
        Assert.Equal((2026, 47), (week.IsoYear, week.IsoWeekNumber));
        Assert.Equal(Prague, week.TimeZoneId);
    }

    [Fact]
    public void SundayEvening_IsStillThisWeek_AndMondayMidnightStartsTheNext()
    {
        var lastSecond = WeekCalculator.GetWeek(Utc(2026, 11, 22, 22, 59, 59), Prague); // Sunday 23:59:59 local
        var firstSecond = WeekCalculator.GetWeek(Utc(2026, 11, 22, 23), Prague);        // Monday 00:00:00 local

        Assert.Equal(47, lastSecond.IsoWeekNumber);
        Assert.Equal(48, firstSecond.IsoWeekNumber);
        Assert.Equal(lastSecond.EndUtc, firstSecond.StartUtc); // no gap and no overlap between weeks
    }

    [Fact]
    public void TheRange_IsHalfOpen()
    {
        var week = WeekCalculator.GetWeek(Utc(2026, 11, 17), Prague);

        Assert.True(week.ContainsUtc(week.StartUtc));                       // Monday 00:00 is in
        Assert.True(week.ContainsUtc(week.EndUtc.AddTicks(-1)));            // the last tick is in
        Assert.False(week.ContainsUtc(week.EndUtc));                        // next Monday 00:00 is out
        Assert.False(week.ContainsUtc(week.StartUtc.AddTicks(-1)));
    }

    [Fact]
    public void WeekDays_AreMondayToSunday()
    {
        var week = WeekCalculator.GetWeek(Utc(2026, 11, 17), Prague);

        var days = week.Days.ToList();
        Assert.Equal(7, days.Count);
        Assert.Equal(DayOfWeek.Monday, days[0].DayOfWeek);
        Assert.Equal(DayOfWeek.Sunday, days[^1].DayOfWeek);
        Assert.True(week.Contains(days[3]));
        Assert.False(week.Contains(days[0].AddDays(-1)));
        Assert.False(week.Contains(days[^1].AddDays(1)));
    }

    [Fact]
    public void LateEveningUtc_IsAlreadyTomorrowInPrague()
    {
        // 23:30 UTC on Sunday is 00:30 on Monday in Prague: the new week.
        var week = WeekCalculator.GetWeek(Utc(2026, 11, 22, 23, 30), Prague);

        Assert.Equal(new DateOnly(2026, 11, 23), week.StartDate);
        Assert.Equal(new DateOnly(2026, 11, 23), WeekCalculator.LocalDate(Utc(2026, 11, 22, 23, 30), Prague));
    }

    [Fact]
    public void AnotherTimeZone_ShiftsTheBoundary()
    {
        var moment = Utc(2026, 11, 22, 23, 30);

        Assert.Equal(new DateOnly(2026, 11, 16), WeekCalculator.GetWeek(moment, "UTC").StartDate); // still Sunday in UTC
        Assert.Equal(new DateOnly(2026, 11, 23), WeekCalculator.GetWeek(moment, Prague).StartDate);
    }

    // ---- daylight saving ----

    [Fact]
    public void TheWeekWithTheSpringChange_Is167Hours()
    {
        // Clocks go forward on Sunday 29 March 2026 (02:00 -> 03:00).
        var week = WeekCalculator.GetWeek(Utc(2026, 3, 25, 12), Prague);

        Assert.Equal(new DateOnly(2026, 3, 23), week.StartDate);
        Assert.Equal(UtcTime(2026, 3, 22, 23), week.StartUtc); // Monday 00:00 CET   = 23:00 UTC
        Assert.Equal(UtcTime(2026, 3, 29, 22), week.EndUtc);   // next Monday 00:00 CEST = 22:00 UTC
        Assert.Equal(167, (week.EndUtc - week.StartUtc).TotalHours);
    }

    [Fact]
    public void TheWeekWithTheAutumnChange_Is169Hours()
    {
        // Clocks go back on Sunday 25 October 2026 (03:00 -> 02:00).
        var week = WeekCalculator.GetWeek(Utc(2026, 10, 21, 12), Prague);

        Assert.Equal(new DateOnly(2026, 10, 19), week.StartDate);
        Assert.Equal(UtcTime(2026, 10, 18, 22), week.StartUtc); // Monday 00:00 CEST = 22:00 UTC
        Assert.Equal(UtcTime(2026, 10, 25, 23), week.EndUtc);   // next Monday 00:00 CET = 23:00 UTC
        Assert.Equal(169, (week.EndUtc - week.StartUtc).TotalHours);
    }

    [Fact]
    public void OnTheChangeDayItself_TheWeekBoundariesStayRight()
    {
        // 29 March 2026, 01:30 UTC = 03:30 CEST, the first hours after the clocks went forward.
        var sunday = WeekCalculator.GetWeek(Utc(2026, 3, 29, 1, 30), Prague);
        var monday = WeekCalculator.GetWeek(Utc(2026, 3, 29, 22), Prague); // Monday 00:00 CEST

        Assert.Equal(new DateOnly(2026, 3, 23), sunday.StartDate);
        Assert.Equal(new DateOnly(2026, 3, 30), monday.StartDate);
    }

    [Theory]
    [InlineData(2026, 3, 29, 2, 30, 3, 30)]   // 02:30 does not exist on the day the clocks go forward -> 03:30 local
    [InlineData(2026, 3, 29, 2, 0, 3, 0)]
    public void ALocalTimeThatDoesNotExist_MovesForwardAnHour(int y, int m, int d, int h, int min, int expectedH, int expectedMin)
    {
        var utc = WeekCalculator.LocalToUtc(new DateTime(y, m, d, h, min, 0), Prague);

        // After the change Prague is UTC+2, so 03:30 local is 01:30 UTC.
        Assert.Equal(new DateTime(y, m, d, expectedH - 2, expectedMin, 0, DateTimeKind.Utc), utc);
    }

    [Fact]
    public void ALocalTimeThatHappensTwice_MeansTheFirstOne()
    {
        // 25 October 2026, 02:30 happens twice. The first (summer time, UTC+2) is 00:30 UTC.
        var utc = WeekCalculator.LocalToUtc(new DateTime(2026, 10, 25, 2, 30, 0), Prague);

        Assert.Equal(UtcTime(2026, 10, 25, 0, 30), utc);
    }

    [Fact]
    public void AnOrdinaryLocalTime_IsConvertedWithTheOffsetOfThatDate()
    {
        Assert.Equal(UtcTime(2026, 1, 15, 11), WeekCalculator.LocalToUtc(new DateTime(2026, 1, 15, 12, 0, 0), Prague)); // winter +1
        Assert.Equal(UtcTime(2026, 7, 15, 10), WeekCalculator.LocalToUtc(new DateTime(2026, 7, 15, 12, 0, 0), Prague)); // summer +2
    }

    // ---- ISO numbering and the year boundary ----

    [Fact]
    public void TheFirstDaysOfJanuary_CanBelongToTheLastWeekOfTheOldYear()
    {
        // 1 January 2027 is a Friday and falls in ISO week 53 of 2026.
        var week = WeekCalculator.GetWeek(Utc(2027, 1, 1, 12), Prague);

        Assert.Equal(new DateOnly(2026, 12, 28), week.StartDate);
        Assert.Equal((2026, 53), (week.IsoYear, week.IsoWeekNumber));
    }

    [Fact]
    public void TheLastDaysOfDecember_CanBelongToWeekOneOfTheNewYear()
    {
        // 31 December 2025 is a Wednesday and falls in ISO week 1 of 2026.
        var week = WeekCalculator.GetWeek(Utc(2025, 12, 31, 12), Prague);

        Assert.Equal(new DateOnly(2025, 12, 29), week.StartDate);
        Assert.Equal((2026, 1), (week.IsoYear, week.IsoWeekNumber));
    }

    [Theory]
    [InlineData(2026, 47, 2026, 11, 16)]
    [InlineData(2026, 1, 2025, 12, 29)]
    [InlineData(2026, 53, 2026, 12, 28)]
    [InlineData(2025, 52, 2025, 12, 22)]
    public void AWeek_CanBeFoundByIsoYearAndNumber(int isoYear, int isoWeek, int y, int m, int d)
    {
        var week = WeekCalculator.GetWeek(isoYear, isoWeek, Prague);

        Assert.Equal(new DateOnly(y, m, d), week.StartDate);
        Assert.Equal((isoYear, isoWeek), (week.IsoYear, week.IsoWeekNumber));
    }

    [Theory]
    [InlineData(2025, 53)]  // 2025 has only 52 weeks
    [InlineData(2026, 54)]
    [InlineData(2026, 0)]
    public void ANonExistingWeekNumber_IsRefused(int isoYear, int isoWeek)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WeekCalculator.GetWeek(isoYear, isoWeek, Prague));
    }

    // ---- navigating ----

    [Fact]
    public void NextAndPrevious_StepByOneWeek()
    {
        var week = WeekCalculator.GetWeek(2026, 47, Prague);

        Assert.Equal(48, WeekCalculator.Next(week).IsoWeekNumber);
        Assert.Equal(46, WeekCalculator.Previous(week).IsoWeekNumber);
        Assert.Equal(week, WeekCalculator.Previous(WeekCalculator.Next(week)));
    }

    [Fact]
    public void Navigating_AcrossTheYearBoundary_FollowsIsoNumbers()
    {
        var weekOne2026 = WeekCalculator.GetWeek(2026, 1, Prague);

        var before = WeekCalculator.Previous(weekOne2026);
        Assert.Equal((2025, 52), (before.IsoYear, before.IsoWeekNumber));

        var week53 = WeekCalculator.GetWeek(2026, 53, Prague);
        var after = WeekCalculator.Next(week53);
        Assert.Equal((2027, 1), (after.IsoYear, after.IsoWeekNumber));
    }

    [Fact]
    public void Navigating_AcrossADaylightSavingChange_KeepsTheBoundariesExact()
    {
        var week = WeekCalculator.GetWeek(Utc(2026, 3, 25), Prague);

        Assert.Equal(week.EndUtc, WeekCalculator.Next(week).StartUtc);
        Assert.Equal(week.StartUtc, WeekCalculator.Previous(week).EndUtc);
    }

    [Fact]
    public void AnUnknownTimeZone_IsReported()
    {
        Assert.Throws<TimeZoneNotFoundException>(() => WeekCalculator.GetWeek(Utc(2026, 11, 17), "Mars/Olympus"));
    }
}
