using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;

namespace HomeImprovements.Tests.Services;

/// <summary>The signed-in user's own history: grouped by week, newest first, filtered, paged.</summary>
public class CompletionHistoryTests : IDisposable
{
    private const string Prague = "Europe/Prague";

    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    // ---- helpers ----

    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0, int s = 0) => new(y, m, d, h, min, s, DateTimeKind.Utc);

    private async Task<(ApplicationUser User, CompletionService Service)> MemberAsync(string email = "jana@home.local")
    {
        var user = await _host.CreateUserAsync(email);
        return (user, _host.CreateCompletionService(user.Id));
    }

    /// <summary>Tuesday 17 November 2026 is in week 47. Week 46 starts Monday 9 November, 45 on 2 November, and so on.</summary>
    private static DateTime InWeek(int isoWeek, DayOfWeek day = DayOfWeek.Wednesday, int hourUtc = 10)
    {
        var monday = new DateOnly(2026, 11, 16).AddDays((isoWeek - 47) * 7);
        var date = monday.AddDays(((int)day + 6) % 7);
        return new DateTime(date.Year, date.Month, date.Day, hourUtc, 0, 0, DateTimeKind.Utc);
    }

    // ---- grouping ----

    [Fact]
    public async Task NoEntries_NoWeeks()
    {
        var (_, service) = await MemberAsync();

        var page = await service.GetMyHistoryAsync();

        Assert.Empty(page.Weeks);
        Assert.False(page.HasMore);
        Assert.Null(page.NextBeforeUtc);
        Assert.Equal(20, page.WeeklyLimit);
    }

    [Fact]
    public async Task EntriesAreGroupedByWeek_NewestWeekFirst_NewestEntryFirst_WithTheSubtotals()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);
        var dishes = await _host.CreateActivityAsync("Mytí nádobí", 2);
        await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(47, DayOfWeek.Monday));
        await _host.AddEntryAsync(user.Id, dishes, 2, InWeek(47, DayOfWeek.Tuesday));
        await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(46, DayOfWeek.Friday));
        await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(46, DayOfWeek.Monday));
        await _host.AddEntryAsync(user.Id, dishes, 2, InWeek(44, DayOfWeek.Sunday));

        var page = await service.GetMyHistoryAsync();

        Assert.Equal([47, 46, 44], page.Weeks.Select(w => w.Week.IsoWeekNumber)); // week 45 has nothing, so it is left out
        Assert.Equal([5, 6, 2], page.Weeks.Select(w => w.WeekPoints));
        Assert.Equal([5, 6, 2], page.Weeks.Select(w => w.ShownPoints));
        Assert.Equal(["Mytí nádobí", "Vysávání"], page.Weeks[0].Entries.Select(e => e.ActivityName)); // Tuesday before Monday
        Assert.Equal([DayOfWeek.Friday, DayOfWeek.Monday], page.Weeks[1].Entries.Select(e => e.CompletedAtUtc.DayOfWeek));
    }

    [Fact]
    public async Task OnlyMyOwnEntries_AreShown()
    {
        var (jana, service) = await MemberAsync();
        var petr = await _host.CreateUserAsync("petr@home.local");
        var vacuum = await _host.CreateActivityAsync();
        await _host.AddEntryAsync(jana.Id, vacuum, 3, InWeek(47));
        await _host.AddEntryAsync(petr.Id, vacuum, 50, InWeek(47));

        var page = await service.GetMyHistoryAsync();

        Assert.Equal(3, Assert.Single(page.Weeks).WeekPoints);
    }

    [Fact]
    public async Task TheWeekBoundary_IsMondayMidnightLocalTime()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        await _host.AddEntryAsync(user.Id, vacuum, 1, Utc(2026, 11, 15, 22, 59, 59)); // Sunday 23:59:59 local: week 46
        await _host.AddEntryAsync(user.Id, vacuum, 2, Utc(2026, 11, 15, 23, 0, 0));   // Monday 00:00:00 local: week 47

        var page = await service.GetMyHistoryAsync();

        Assert.Equal([(47, 2), (46, 1)], page.Weeks.Select(w => (w.Week.IsoWeekNumber, w.WeekPoints)));
    }

    [Fact]
    public async Task ThePointsAreTheEntrysOwn_NotTheActivitysCurrentValue()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);
        await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(47));
        await using (var db = _host.DbFactory.CreateDbContext())
        {
            db.Activities.Single().StoryPoints = 40;
            await db.SaveChangesAsync();
        }

        Assert.Equal(3, (await service.GetMyHistoryAsync()).Weeks.Single().WeekPoints);
    }

    // ---- paging ----

    [Fact]
    public async Task AFewWeeksAtATime_ThenTheNextPage()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        foreach (var week in new[] { 47, 46, 45, 44, 43, 42 })
        {
            await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(week));
        }

        var first = await service.GetMyHistoryAsync(weeks: 4);

        Assert.Equal([47, 46, 45, 44], first.Weeks.Select(w => w.Week.IsoWeekNumber));
        Assert.True(first.HasMore);
        Assert.Equal(first.Weeks[^1].Week.StartUtc, first.NextBeforeUtc); // continue before the oldest week shown

        var second = await service.GetMyHistoryAsync(beforeUtc: first.NextBeforeUtc, weeks: 4);

        Assert.Equal([43, 42], second.Weeks.Select(w => w.Week.IsoWeekNumber));
        Assert.False(second.HasMore);
        Assert.Null(second.NextBeforeUtc);
    }

    [Fact]
    public async Task ExactlyAFullPage_HasNoMore()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        foreach (var week in new[] { 47, 46, 45, 44 })
        {
            await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(week));
        }

        var page = await service.GetMyHistoryAsync(weeks: 4);

        Assert.Equal(4, page.Weeks.Count);
        Assert.False(page.HasMore);
    }

    [Fact]
    public async Task TheWeekCountIsKeptInReasonableBounds()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        foreach (var week in new[] { 47, 46, 45 })
        {
            await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(week));
        }

        Assert.Single((await service.GetMyHistoryAsync(weeks: 0)).Weeks);
        Assert.Equal(3, (await service.GetMyHistoryAsync(weeks: 1000)).Weeks.Count);
    }

    // ---- filters ----

    [Fact]
    public async Task FilteringByActivity_ShowsOnlyThose_ButTheWeekTotalStaysTheWholeWeek()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);
        var dishes = await _host.CreateActivityAsync("Mytí nádobí", 2);
        await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(47, DayOfWeek.Monday));
        await _host.AddEntryAsync(user.Id, dishes, 2, InWeek(47, DayOfWeek.Tuesday));
        await _host.AddEntryAsync(user.Id, dishes, 2, InWeek(46));

        var page = await service.GetMyHistoryAsync(new HistoryFilter(ActivityIds: [dishes]));

        Assert.Equal([47, 46], page.Weeks.Select(w => w.Week.IsoWeekNumber));
        Assert.Equal([5, 2], page.Weeks.Select(w => w.WeekPoints));   // the whole week, as in the overview
        Assert.Equal([2, 2], page.Weeks.Select(w => w.ShownPoints));  // only what matches
        Assert.All(page.Weeks.SelectMany(w => w.Entries), e => Assert.Equal("Mytí nádobí", e.ActivityName));
    }

    [Fact]
    public async Task SeveralActivities_AreOrTogether()
    {
        var (user, service) = await MemberAsync();
        var a = await _host.CreateActivityAsync("A");
        var b = await _host.CreateActivityAsync("B");
        var c = await _host.CreateActivityAsync("C");
        foreach (var id in new[] { a, b, c }) await _host.AddEntryAsync(user.Id, id, 1, InWeek(47, hourUtc: 8 + id));

        var page = await service.GetMyHistoryAsync(new HistoryFilter(ActivityIds: [a, c]));

        Assert.Equal(2, page.Weeks.Single().Entries.Count);
    }

    [Fact]
    public async Task WeeksWithoutMatchingEntries_AreLeftOut()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání");
        var dishes = await _host.CreateActivityAsync("Mytí nádobí");
        await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(47));
        await _host.AddEntryAsync(user.Id, dishes, 2, InWeek(46));

        var page = await service.GetMyHistoryAsync(new HistoryFilter(ActivityIds: [vacuum]));

        Assert.Equal([47], page.Weeks.Select(w => w.Week.IsoWeekNumber));
    }

    [Fact]
    public async Task TheDateRange_IncludesBothEndDaysCompletely()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        // Monday 9 Nov ... Wednesday 11 Nov in Prague (winter: UTC+1)
        await _host.AddEntryAsync(user.Id, vacuum, 1, Utc(2026, 11, 8, 22, 59, 59));  // Sunday 23:59:59 local: before the range
        await _host.AddEntryAsync(user.Id, vacuum, 2, Utc(2026, 11, 8, 23, 0, 0));    // Monday 00:00:00 local: first moment of the range
        await _host.AddEntryAsync(user.Id, vacuum, 4, Utc(2026, 11, 11, 22, 59, 59)); // Wednesday 23:59:59 local: last moment
        await _host.AddEntryAsync(user.Id, vacuum, 8, Utc(2026, 11, 11, 23, 0, 0));   // Thursday 00:00:00 local: after the range

        var page = await service.GetMyHistoryAsync(new HistoryFilter(From: new DateOnly(2026, 11, 9), To: new DateOnly(2026, 11, 11)));

        Assert.Equal([2, 4], page.Weeks.Single().Entries.Select(e => e.StoryPoints).Order());
    }

    [Fact]
    public async Task FromAlone_AndToAlone_Work()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        await _host.AddEntryAsync(user.Id, vacuum, 1, InWeek(44));
        await _host.AddEntryAsync(user.Id, vacuum, 2, InWeek(47));

        var from = await service.GetMyHistoryAsync(new HistoryFilter(From: new DateOnly(2026, 11, 16)));
        var to = await service.GetMyHistoryAsync(new HistoryFilter(To: new DateOnly(2026, 11, 15)));

        Assert.Equal([47], from.Weeks.Select(w => w.Week.IsoWeekNumber));
        Assert.Equal([44], to.Weeks.Select(w => w.Week.IsoWeekNumber));
    }

    [Fact]
    public async Task FiltersAndPaging_WorkTogether()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání");
        var dishes = await _host.CreateActivityAsync("Mytí nádobí");
        foreach (var week in new[] { 47, 46, 45 })
        {
            await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(week));
            await _host.AddEntryAsync(user.Id, dishes, 2, InWeek(week, hourUtc: 12));
        }

        var first = await service.GetMyHistoryAsync(new HistoryFilter(ActivityIds: [vacuum]), weeks: 2);
        var second = await service.GetMyHistoryAsync(new HistoryFilter(ActivityIds: [vacuum]), first.NextBeforeUtc, weeks: 2);

        Assert.Equal([47, 46], first.Weeks.Select(w => w.Week.IsoWeekNumber));
        Assert.True(first.HasMore);
        Assert.Equal([45], second.Weeks.Select(w => w.Week.IsoWeekNumber));
        Assert.False(second.HasMore);
    }

    // ---- flags and choices ----

    [Fact]
    public async Task EachEntry_SaysWhetherItCanBeUndoneOrWasChangedByAnAdmin()
    {
        var (user, service) = await MemberAsync();
        var vacuum = await _host.CreateActivityAsync();
        await _host.AddEntryAsync(user.Id, vacuum, 1, InWeek(47, DayOfWeek.Monday), createdAtUtc: Utc(2026, 11, 16, 10));     // yesterday
        await _host.AddEntryAsync(user.Id, vacuum, 2, InWeek(47, DayOfWeek.Tuesday, 6), createdAtUtc: Utc(2026, 11, 17, 6));   // today
        await _host.AddEntryAsync(user.Id, vacuum, 3, InWeek(47, DayOfWeek.Tuesday, 7), createdAtUtc: Utc(2026, 11, 17, 7), changedByAdmin: true);

        var entries = (await service.GetMyHistoryAsync()).Weeks.Single().Entries.ToDictionary(e => e.StoryPoints);

        Assert.False(entries[1].CanUndo);
        Assert.True(entries[2].CanUndo);
        Assert.False(entries[3].CanUndo);
        Assert.True(entries[3].ChangedByAdmin);
        Assert.False(entries[2].ChangedByAdmin);
    }

    [Fact]
    public async Task TheActivityChoices_AreMyActivities_Distinct_InCzechOrder()
    {
        var (user, service) = await MemberAsync();
        var petr = await _host.CreateUserAsync("petr@home.local");
        var zehleni = await _host.CreateActivityAsync("Žehlení");
        var cisteni = await _host.CreateActivityAsync("Čištění");
        var auto = await _host.CreateActivityAsync("Auto");
        var others = await _host.CreateActivityAsync("Jen Petr");
        await _host.AddEntryAsync(user.Id, zehleni, 1, InWeek(47, hourUtc: 8));
        await _host.AddEntryAsync(user.Id, zehleni, 1, InWeek(47, hourUtc: 9)); // twice: still one choice
        await _host.AddEntryAsync(user.Id, cisteni, 1, InWeek(47, hourUtc: 10));
        await _host.AddEntryAsync(user.Id, auto, 1, InWeek(47, hourUtc: 11));
        await _host.AddEntryAsync(petr.Id, others, 1, InWeek(47));

        var choices = await service.GetMyActivityChoicesAsync();

        Assert.Equal(["Auto", "Čištění", "Žehlení"], choices.Select(c => c.Name));
    }

    // ---- who may look ----

    [Fact]
    public async Task SignedOut_AndDeactivated_AreRefused()
    {
        var gone = await _host.CreateUserAsync("karel@home.local", isActive: false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateCompletionService(null).GetMyHistoryAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateCompletionService(gone.Id).GetMyHistoryAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateCompletionService(null).GetMyActivityChoicesAsync());
    }
}
