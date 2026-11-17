using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Tests.Services;

public class CompletionServiceTests : IDisposable
{
    private const string Prague = "Europe/Prague";

    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    // ---- helpers ----

    private static DateTimeOffset Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, TimeSpan.Zero);

    private static DateOnly Day(int y, int m, int d) => new(y, m, d);

    /// <summary>The start of every test: Tuesday 17 November 2026, 09:00 in Prague (08:00 UTC).</summary>
    private void SetNow(DateTimeOffset now) => _host.Time.SetUtcNow(now);

    private async Task<(ApplicationUser User, CompletionService Service)> MemberAsync(string email = "jana@home.local")
    {
        var user = await _host.CreateUserAsync(email);
        return (user, _host.CreateCompletionService(user.Id));
    }

    private async Task<List<ActivityCompletion>> StoredAsync()
    {
        await using var db = _host.DbFactory.CreateDbContext();
        return await db.ActivityCompletions.OrderBy(c => c.Id).ToListAsync();
    }

    private async Task AddOldEntryAsync(string userId, int activityId, int points, DateTime completedAtUtc)
    {
        await using var db = _host.DbFactory.CreateDbContext();
        db.ActivityCompletions.Add(new ActivityCompletion
        {
            UserId = userId, ActivityId = activityId, StoryPoints = points,
            CompletedAtUtc = completedAtUtc, CreatedAtUtc = completedAtUtc,
        });
        await db.SaveChangesAsync();
    }

    private static async Task<DomainException> AssertRefusedAsync(Func<Task> action, string expectedPart)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(action);
        Assert.Contains(expectedPart, ex.Message);
        return ex;
    }

    // ---- recording for today ----

    [Fact]
    public async Task Recording_StoresTheEntry_ForTheSignedInUser_WithACopyOfThePoints()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);

        var result = await service.RecordAsync(vacuum);

        var stored = Assert.Single(await StoredAsync());
        Assert.Equal(user.Id, stored.UserId);
        Assert.Equal(vacuum, stored.ActivityId);
        Assert.Equal(3, stored.StoryPoints);
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, stored.CompletedAtUtc);   // now
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, stored.CreatedAtUtc);
        Assert.Equal(DateTimeKind.Utc, stored.CompletedAtUtc.Kind);
        Assert.Equal(("Vysávání", 3, Day(2026, 11, 17)), (result.Completion.ActivityName, result.Completion.StoryPoints, result.Completion.Day));
        Assert.Equal(stored.Id, result.Completion.Id);
    }

    [Fact]
    public async Task TheUser_AlwaysComesFromTheSession_EachUserRecordsForThemselves()
    {
        var (jana, janaService) = await MemberAsync("jana@home.local");
        var (petr, petrService) = await MemberAsync("petr@home.local");
        var vacuum = await _host.CreateActivityAsync();

        await janaService.RecordAsync(vacuum);
        await petrService.RecordAsync(vacuum);

        var stored = await StoredAsync();
        Assert.Equal([jana.Id, petr.Id], stored.Select(c => c.UserId));
    }

    [Fact]
    public async Task LaterChangesToTheActivity_DoNotChangeTheEntry()
    {
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync(storyPoints: 3);
        await service.RecordAsync(vacuum);

        await using (var db = _host.DbFactory.CreateDbContext())
        {
            (await db.Activities.SingleAsync()).StoryPoints = 9;
            await db.SaveChangesAsync();
        }

        Assert.Equal(3, Assert.Single(await StoredAsync()).StoryPoints);
    }

    // ---- which activity ----

    [Fact]
    public async Task AnInactiveActivity_IsRefusedOnTheServer_AndNothingIsStored()
    {
        var (_, service) = await MemberAsync();
        var old = await _host.CreateActivityAsync("Staré", isActive: false);

        await AssertRefusedAsync(() => service.RecordAsync(old), "už není aktivní");

        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task AnUnknownActivity_IsRefused()
    {
        var (_, service) = await MemberAsync();

        await AssertRefusedAsync(() => service.RecordAsync(12345), "nebyla nalezena");
    }

    // ---- the day ----

    [Fact]
    public async Task AnEarlierDayOfThisWeek_IsRecordedAtTheCurrentTimeOfThatDay()
    {
        // Now: Tuesday 09:00 Prague. Monday 09:00 Prague is 08:00 UTC.
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();

        var result = await service.RecordAsync(vacuum, Day(2026, 11, 16));

        var stored = Assert.Single(await StoredAsync());
        Assert.Equal(new DateTime(2026, 11, 16, 8, 0, 0, DateTimeKind.Utc), stored.CompletedAtUtc);
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, stored.CreatedAtUtc); // the real moment of recording
        Assert.Equal(Day(2026, 11, 16), result.Completion.Day);
        Assert.True(stored.CompletedAtUtc < stored.CreatedAtUtc);
    }

    [Fact]
    public async Task ABackdatedEntry_CountsInTheCurrentWeek()
    {
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync(storyPoints: 3);

        var result = await service.RecordAsync(vacuum, Day(2026, 11, 16)); // Monday

        Assert.Equal(3, result.WeekPoints);
        Assert.Equal(3, (await service.GetRecordingContextAsync()).WeekPoints);
    }

    [Theory]
    [InlineData(22, 30)]   // 23:30 Prague on Tuesday
    [InlineData(23, 5)]    // 00:05 Prague on Wednesday: still "this week", the day is already Wednesday
    [InlineData(0, 5)]
    [InlineData(12, 0)]
    public async Task ABackdatedEntry_AlwaysFallsInsideTheChosenLocalDay(int utcHour, int utcMinute)
    {
        SetNow(Utc(2026, 11, 17, utcHour, utcMinute));
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        var monday = Day(2026, 11, 16);

        await service.RecordAsync(vacuum, monday);

        var completed = Assert.Single(await StoredAsync()).CompletedAtUtc;
        Assert.Equal(monday, WeekCalculator.LocalDate(new DateTimeOffset(completed, TimeSpan.Zero), Prague));
        Assert.True(completed < _host.Time.GetUtcNow().UtcDateTime);
    }

    [Fact]
    public async Task OnASunday_EveryDayOfTheWeekCanBeChosen()
    {
        SetNow(Utc(2026, 11, 22, 18)); // Sunday 19:00 Prague
        var (_, service) = await MemberAsync();
        var activities = new List<int>();
        for (var i = 0; i < 7; i++) activities.Add(await _host.CreateActivityAsync($"Činnost {i}"));

        var days = (await service.GetRecordingContextAsync()).Days;
        Assert.Equal(7, days.Count);
        Assert.Equal(Day(2026, 11, 16), days[0]);
        Assert.Equal(Day(2026, 11, 22), days[^1]);

        for (var i = 0; i < 7; i++) await service.RecordAsync(activities[i], days[i]);

        Assert.Equal(7, (await StoredAsync()).Count);
    }

    [Theory]
    [InlineData(2026, 11, 18)]   // tomorrow
    [InlineData(2026, 11, 22)]   // later this week
    [InlineData(2026, 11, 15)]   // last week's Sunday
    [InlineData(2026, 11, 9)]    // two weeks ago
    [InlineData(2025, 11, 17)]   // a year ago
    public async Task ADayOutsideTheCurrentWeekToToday_IsRefused_EvenWhenTheServiceIsCalledDirectly(int y, int m, int d)
    {
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();

        await AssertRefusedAsync(() => service.RecordAsync(vacuum, Day(y, m, d)), CompletionService.OutsideWeekMessage);

        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task OnAMonday_OnlyTodayIsAvailable()
    {
        SetNow(Utc(2026, 11, 16, 9)); // Monday 10:00 Prague
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();

        var context = await service.GetRecordingContextAsync();
        Assert.Equal([Day(2026, 11, 16)], context.Days);

        await AssertRefusedAsync(() => service.RecordAsync(vacuum, Day(2026, 11, 15)), CompletionService.OutsideWeekMessage);
        await service.RecordAsync(vacuum, Day(2026, 11, 16));
    }

    [Fact]
    public async Task JustAfterMidnight_TodayIsTheNewDay_InTheHouseholdTimeZone()
    {
        SetNow(Utc(2026, 11, 22, 23, 30)); // Sunday 23:30 UTC = Monday 00:30 in Prague: a new week has begun
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();

        var context = await service.GetRecordingContextAsync();

        Assert.Equal(Day(2026, 11, 23), context.Today);
        Assert.Equal([Day(2026, 11, 23)], context.Days);
        await AssertRefusedAsync(() => service.RecordAsync(vacuum, Day(2026, 11, 22)), CompletionService.OutsideWeekMessage);
    }

    [Fact]
    public async Task TheTimeZoneFromTheSettings_DecidesWhatTodayIs()
    {
        await _host.ConfigureAsync(timeZoneId: "UTC");
        SetNow(Utc(2026, 11, 22, 23, 30)); // still Sunday in UTC
        var (_, service) = await MemberAsync();

        var context = await service.GetRecordingContextAsync();

        Assert.Equal(Day(2026, 11, 22), context.Today);
        Assert.Equal(7, context.Days.Count);
    }

    [Fact]
    public async Task ABackdatedEntry_InAWeekWithADaylightSavingChange_UsesThatDaysOffset()
    {
        SetNow(Utc(2026, 3, 29, 10)); // Sunday 29 March 2026, 12:00 Prague (summer time already)
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();

        await service.RecordAsync(vacuum, Day(2026, 3, 23)); // Monday, still winter time: 12:00 local is 11:00 UTC

        Assert.Equal(new DateTime(2026, 3, 23, 11, 0, 0, DateTimeKind.Utc), Assert.Single(await StoredAsync()).CompletedAtUtc);
    }

    // ---- double submit ----

    [Fact]
    public async Task TheSameEntrySavedAgainAtOnce_IsTakenForADoubleTap()
    {
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        await service.RecordAsync(vacuum);

        _host.Time.Advance(TimeSpan.FromSeconds(CompletionService.DoubleSubmitSeconds - 1));
        await AssertRefusedAsync(() => service.RecordAsync(vacuum), "právě uložen");

        Assert.Single(await StoredAsync());
    }

    [Fact]
    public async Task TheSameEntry_CanBeSavedAgainAfterTheShortWait()
    {
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        await service.RecordAsync(vacuum);

        _host.Time.Advance(TimeSpan.FromSeconds(CompletionService.DoubleSubmitSeconds + 1));
        await service.RecordAsync(vacuum);

        Assert.Equal(2, (await StoredAsync()).Count);
    }

    [Fact]
    public async Task OneActivityForSeveralDaysInARow_IsNotADoubleSubmit()
    {
        SetNow(Utc(2026, 11, 19, 8)); // Thursday
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();

        await service.RecordAsync(vacuum, Day(2026, 11, 16));
        await service.RecordAsync(vacuum, Day(2026, 11, 17));
        await service.RecordAsync(vacuum, Day(2026, 11, 18));
        await service.RecordAsync(vacuum);

        Assert.Equal(4, (await StoredAsync()).Count);
    }

    [Fact]
    public async Task DifferentActivities_AtTheSameMoment_AreNotADoubleSubmit()
    {
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání");
        var dishes = await _host.CreateActivityAsync("Mytí nádobí");

        await service.RecordAsync(vacuum);
        await service.RecordAsync(dishes);

        Assert.Equal(2, (await StoredAsync()).Count);
    }

    [Fact]
    public async Task TwoUsers_RecordingTheSameActivityAtOnce_AreIndependent()
    {
        var (_, jana) = await MemberAsync("jana@home.local");
        var (_, petr) = await MemberAsync("petr@home.local");
        var vacuum = await _host.CreateActivityAsync();

        await jana.RecordAsync(vacuum);
        await petr.RecordAsync(vacuum);

        Assert.Equal(2, (await StoredAsync()).Count);
    }

    // ---- the weekly total and the limit ----

    [Fact]
    public async Task TheWeekTotal_CountsOnlyTheCurrentWeek_AndOnlyMyEntries()
    {
        var (jana, service) = await MemberAsync("jana@home.local");
        var (petr, _) = await MemberAsync("petr@home.local");
        var vacuum = await _host.CreateActivityAsync(storyPoints: 3);

        // Monday 00:00 local (23:00 UTC the evening before) is the first moment of the week; one tick earlier is last week.
        await AddOldEntryAsync(jana.Id, vacuum, 4, new DateTime(2026, 11, 15, 23, 0, 0, DateTimeKind.Utc));
        await AddOldEntryAsync(jana.Id, vacuum, 100, new DateTime(2026, 11, 15, 22, 59, 59, DateTimeKind.Utc));
        await AddOldEntryAsync(petr.Id, vacuum, 50, new DateTime(2026, 11, 17, 7, 0, 0, DateTimeKind.Utc));

        var context = await service.GetRecordingContextAsync();

        Assert.Equal(4, context.WeekPoints);
        Assert.Equal(20, context.WeeklyLimit);
    }

    [Fact]
    public async Task ReachingTheLimit_IsReportedOnce()
    {
        await _host.ConfigureAsync(weeklyLimit: 10);
        SetNow(Utc(2026, 11, 19, 8));
        var (_, service) = await MemberAsync();
        var big = await _host.CreateActivityAsync("Velká", 4);
        var small = await _host.CreateActivityAsync("Malá", 2);

        var first = await service.RecordAsync(big, Day(2026, 11, 16));    // 4
        var second = await service.RecordAsync(big, Day(2026, 11, 17));   // 8
        var third = await service.RecordAsync(small, Day(2026, 11, 18));  // 10: exactly the limit
        var fourth = await service.RecordAsync(small, Day(2026, 11, 19)); // 12: already reached before

        Assert.Equal([4, 8, 10, 12], new[] { first, second, third, fourth }.Select(r => r.WeekPoints));
        Assert.Equal([false, false, true, false], new[] { first, second, third, fourth }.Select(r => r.LimitReachedNow));
        Assert.All(new[] { first, second, third, fourth }, r => Assert.Equal(10, r.WeeklyLimit));
    }

    [Fact]
    public async Task AnEntryThatJumpsOverTheLimit_CountsAsReaching()
    {
        await _host.ConfigureAsync(weeklyLimit: 5);
        var (_, service) = await MemberAsync();
        var big = await _host.CreateActivityAsync("Velká", 8);

        Assert.True((await service.RecordAsync(big)).LimitReachedNow);
    }

    // ---- recent entries ----

    [Fact]
    public async Task Recent_ListsMyLatestEntries_MostRecentlyRecordedFirst_WithNameIconAndPoints()
    {
        var (_, service) = await MemberAsync();
        var (_, other) = await MemberAsync("petr@home.local");
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3, icon: "CleaningServices");
        var dishes = await _host.CreateActivityAsync("Mytí nádobí", 2, icon: "Soap");

        await service.RecordAsync(vacuum);
        _host.Time.Advance(TimeSpan.FromMinutes(5));
        await service.RecordAsync(dishes);
        await other.RecordAsync(vacuum); // somebody else's: must not show up
        _host.Time.Advance(TimeSpan.FromMinutes(5));
        await service.RecordAsync(vacuum, Day(2026, 11, 16)); // recorded last, although it is for Monday

        var recent = await service.GetMyRecentAsync();

        Assert.Equal(["Vysávání", "Mytí nádobí", "Vysávání"], recent.Select(r => r.ActivityName));
        Assert.Equal([3, 2, 3], recent.Select(r => r.StoryPoints));
        Assert.Equal(["CleaningServices", "Soap", "CleaningServices"], recent.Select(r => r.Icon));
        Assert.Equal(new DateTime(2026, 11, 16, 8, 10, 0, DateTimeKind.Utc), recent[0].CompletedAtUtc); // the backdated one
    }

    [Fact]
    public async Task Recent_RespectsTheCount_AndKeepsEntriesOfActivitiesDeactivatedLater()
    {
        var (_, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        for (var i = 0; i < 4; i++)
        {
            await service.RecordAsync(vacuum);
            _host.Time.Advance(TimeSpan.FromMinutes(1));
        }

        await using (var db = _host.DbFactory.CreateDbContext())
        {
            (await db.Activities.SingleAsync()).IsActive = false;
            await db.SaveChangesAsync();
        }

        Assert.Equal(2, (await service.GetMyRecentAsync(2)).Count);
        Assert.Equal(4, (await service.GetMyRecentAsync(10)).Count);
        Assert.Single(await service.GetMyRecentAsync(0)); // a nonsense count is clamped to at least one
    }

    // ---- who may use it ----

    [Fact]
    public async Task SignedOut_CannotUseAnything()
    {
        var service = _host.CreateCompletionService(null);
        var vacuum = await _host.CreateActivityAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(vacuum));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetRecordingContextAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetMyRecentAsync());
        Assert.Empty(await StoredAsync());
    }

    [Fact]
    public async Task ADeactivatedUser_WithAStaleCookie_CannotRecord()
    {
        var user = await _host.CreateUserAsync("jana@home.local", isActive: false);
        var service = _host.CreateCompletionService(user.Id);
        var vacuum = await _host.CreateActivityAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RecordAsync(vacuum));
        Assert.Empty(await StoredAsync());
    }
}
