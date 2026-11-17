using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Tests.Services;

public class OverviewServiceTests : IDisposable
{
    private const string Prague = "Europe/Prague";

    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    // ---- helpers ----

    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0, int s = 0) => new(y, m, d, h, min, s, DateTimeKind.Utc);

    /// <summary>"Now" is Tuesday 17 November 2026, so the current week is 47 (16. 11. - 22. 11.) and the last finished one 46.</summary>
    private WeekRange CurrentWeek => WeekCalculator.GetWeek(_host.Time.GetUtcNow(), Prague);

    private WeekRange LastWeek => WeekCalculator.Previous(CurrentWeek);

    private async Task<ApplicationUser> UserAsync(string name, bool active = true, DateTime? created = null) =>
        await _host.CreateUserAsync($"{Slug(name)}@home.local", displayName: name, isActive: active,
            createdAtUtc: created ?? Utc(2026, 1, 1));

    /// <summary>An ASCII e-mail name: Identity does not accept "č" or "ů" in a user name.</summary>
    private static string Slug(string name)
    {
        var plain = new string(name.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray());
        return plain.ToLowerInvariant().Replace(' ', '.');
    }

    private async Task AddAsync(string userId, int activityId, int points, DateTime completedUtc)
    {
        await using var db = _host.DbFactory.CreateDbContext();
        db.ActivityCompletions.Add(new ActivityCompletion
        {
            UserId = userId, ActivityId = activityId, StoryPoints = points, CompletedAtUtc = completedUtc, CreatedAtUtc = completedUtc,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Someone to ask for the overview. Everybody may, so it is just a normal member.</summary>
    private async Task<(ApplicationUser Caller, OverviewService Service)> CallerAsync()
    {
        var caller = await UserAsync("Adam");
        return (caller, _host.CreateOverviewService(caller.Id));
    }

    private static MemberProgress Member(WeeklyOverview overview, string name) => overview.Members.Single(m => m.DisplayName == name);

    // ---- who is listed, in which order ----

    [Fact]
    public async Task EveryActiveMember_IsListed_EvenWithZeroPoints_MostPointsFirst_ThenCzechAlphabetically()
    {
        var (adam, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync(storyPoints: 3);
        var cech = await UserAsync("Čech");
        var zdena = await UserAsync("Zdena");
        var bozena = await UserAsync("Božena");
        await AddAsync(zdena.Id, vacuum, 5, Utc(2026, 11, 16, 10));
        await AddAsync(bozena.Id, vacuum, 5, Utc(2026, 11, 16, 11));

        var overview = await service.GetWeeklyOverviewAsync(CurrentWeek);

        // Points first (Božena and Zdena tie on 5), then the members with nothing: Adam, Čech ("Č" comes after "A").
        Assert.Equal(["Božena", "Zdena", "Adam", "Čech"], overview.Members.Select(m => m.DisplayName));
        Assert.Equal(0, Member(overview, "Čech").Points);
        Assert.NotNull(adam);
    }

    [Fact]
    public async Task ADeactivatedMember_DoesNotShowInTheCurrentWeek_EvenWithEntries()
    {
        var (_, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        var gone = await UserAsync("Karel", active: false);
        await AddAsync(gone.Id, vacuum, 7, Utc(2026, 11, 16, 10));

        var overview = await service.GetWeeklyOverviewAsync(CurrentWeek);

        Assert.DoesNotContain(overview.Members, m => m.DisplayName == "Karel");
        Assert.Equal(0, overview.FamilyTotal); // the total is the sum of the members that are shown
    }

    [Fact]
    public async Task ADeactivatedMember_StillShowsInAFinishedWeek_WhenTheyHaveEntries()
    {
        var (_, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        var karel = await UserAsync("Karel", active: false);
        await UserAsync("Bez záznamů", active: false);
        await AddAsync(karel.Id, vacuum, 5, Utc(2026, 11, 10, 10));

        var overview = await service.GetWeeklyOverviewAsync(LastWeek);

        var shown = Member(overview, "Karel");
        Assert.Equal(5, shown.Points);
        Assert.False(shown.IsActive);
        Assert.DoesNotContain(overview.Members, m => m.DisplayName == "Bez záznamů"); // deactivated and nothing to show
    }

    [Fact]
    public async Task AMemberCreatedAfterAFinishedWeek_IsNotListedThere_ButIsInTheCurrentWeek()
    {
        var (_, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        var newcomer = await UserAsync("Nováček", created: Utc(2026, 11, 16, 12)); // joined this week

        Assert.DoesNotContain((await service.GetWeeklyOverviewAsync(LastWeek)).Members, m => m.DisplayName == "Nováček");
        Assert.Contains((await service.GetWeeklyOverviewAsync(CurrentWeek)).Members, m => m.DisplayName == "Nováček");
        Assert.NotNull(vacuum.ToString());
        Assert.NotNull(newcomer);
    }

    [Fact]
    public async Task AMemberWhoExistedInAFinishedWeek_IsListedThereWithZero()
    {
        var (_, service) = await CallerAsync();
        await UserAsync("Ema", created: Utc(2026, 11, 1));

        var overview = await service.GetWeeklyOverviewAsync(LastWeek);

        Assert.Equal(0, Member(overview, "Ema").Points);
    }

    [Fact]
    public async Task AMemberWithEntriesInAWeekBeforeTheirAccountDate_IsStillListed()
    {
        // e.g. an admin back-dated an entry for somebody added later: the points must not vanish.
        var (_, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        var late = await UserAsync("Pozdě", created: Utc(2026, 11, 16, 12));
        await AddAsync(late.Id, vacuum, 3, Utc(2026, 11, 10, 10));

        Assert.Equal(3, Member(await service.GetWeeklyOverviewAsync(LastWeek), "Pozdě").Points);
    }

    [Fact]
    public async Task AFutureWeek_ListsTheActiveMembers_WithZero()
    {
        var (_, service) = await CallerAsync();

        var overview = await service.GetWeeklyOverviewAsync(WeekCalculator.Next(CurrentWeek));

        Assert.Equal(["Adam"], overview.Members.Select(m => m.DisplayName));
        Assert.Equal(0, overview.FamilyTotal);
    }

    // ---- the points ----

    [Fact]
    public async Task ThePoints_AreTheSumOfTheEntriesInTheHalfOpenWeek()
    {
        var (adam, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        var week = CurrentWeek;

        await AddAsync(adam.Id, vacuum, 1, week.StartUtc);                      // Monday 00:00 local: in
        await AddAsync(adam.Id, vacuum, 2, week.EndUtc.AddTicks(-1));           // the very last moment: in
        await AddAsync(adam.Id, vacuum, 100, week.EndUtc);                      // next Monday 00:00: out
        await AddAsync(adam.Id, vacuum, 200, week.StartUtc.AddTicks(-1));       // just before: out

        var me = Member(await service.GetWeeklyOverviewAsync(week), "Adam");

        Assert.Equal(3, me.Points);
        Assert.Equal(2, me.CompletionCount);
    }

    [Fact]
    public async Task SundayAt2359_CountsInThatWeek_AndMondayAtMidnightInTheNext()
    {
        var (adam, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        _host.Time.SetUtcNow(new DateTimeOffset(2026, 11, 25, 8, 0, 0, TimeSpan.Zero)); // a later Wednesday, so both weeks are finished

        await AddAsync(adam.Id, vacuum, 4, Utc(2026, 11, 22, 22, 59, 59)); // Sunday 23:59:59 in Prague
        await AddAsync(adam.Id, vacuum, 8, Utc(2026, 11, 22, 23, 0, 0));   // Monday 00:00:00 in Prague

        var week47 = WeekCalculator.GetWeek(2026, 47, Prague);
        var week48 = WeekCalculator.GetWeek(2026, 48, Prague);

        Assert.Equal(4, Member(await service.GetWeeklyOverviewAsync(week47), "Adam").Points);
        Assert.Equal(8, Member(await service.GetWeeklyOverviewAsync(week48), "Adam").Points);
    }

    [Fact]
    public async Task ThePoints_ComeFromTheEntries_NotFromTheActivitiesCurrentValue()
    {
        var (adam, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync(storyPoints: 3);
        await AddAsync(adam.Id, vacuum, 3, Utc(2026, 11, 16, 10));

        await using (var db = _host.DbFactory.CreateDbContext())
        {
            (await db.Activities.SingleAsync()).StoryPoints = 50;
            await db.SaveChangesAsync();
        }

        Assert.Equal(3, Member(await service.GetWeeklyOverviewAsync(CurrentWeek), "Adam").Points);
    }

    [Fact]
    public async Task EntriesOfOtherWeeks_AndOfOtherMembers_AreNotMixedUp()
    {
        var (adam, service) = await CallerAsync();
        var ema = await UserAsync("Ema");
        var vacuum = await _host.CreateActivityAsync();
        await AddAsync(adam.Id, vacuum, 3, Utc(2026, 11, 16, 10));   // this week
        await AddAsync(adam.Id, vacuum, 50, Utc(2026, 11, 10, 10));  // last week
        await AddAsync(ema.Id, vacuum, 6, Utc(2026, 11, 16, 10));

        var current = await service.GetWeeklyOverviewAsync(CurrentWeek);
        var last = await service.GetWeeklyOverviewAsync(LastWeek);

        Assert.Equal(3, Member(current, "Adam").Points);
        Assert.Equal(6, Member(current, "Ema").Points);
        Assert.Equal(50, Member(last, "Adam").Points);
    }

    [Fact]
    public async Task TheBreakdown_GroupsByActivity_MostPointsFirst_AndKeepsDeactivatedActivities()
    {
        var (adam, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3, icon: "CleaningServices");
        var dishes = await _host.CreateActivityAsync("Mytí nádobí", 2, icon: "Soap");
        var old = await _host.CreateActivityAsync("Stará činnost", 5, isActive: false, icon: "Pets");
        await AddAsync(adam.Id, vacuum, 3, Utc(2026, 11, 16, 8));
        await AddAsync(adam.Id, vacuum, 3, Utc(2026, 11, 16, 9));
        await AddAsync(adam.Id, dishes, 2, Utc(2026, 11, 16, 10));
        await AddAsync(adam.Id, old, 5, Utc(2026, 11, 16, 11));

        var me = Member(await service.GetWeeklyOverviewAsync(CurrentWeek), "Adam");

        Assert.Equal(4, me.CompletionCount);
        Assert.Equal(
            [("Vysávání", 2, 6, "CleaningServices"), ("Stará činnost", 1, 5, "Pets"), ("Mytí nádobí", 1, 2, "Soap")],
            me.Activities.Select(a => (a.ActivityName, a.Count, a.Points, a.Icon)));
    }

    // ---- the limit ----

    [Fact]
    public async Task TheLimit_IsTheAdminSetting_AndRemainingFollowsIt()
    {
        await _host.ConfigureAsync(weeklyLimit: 25);
        var (adam, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        await AddAsync(adam.Id, vacuum, 10, Utc(2026, 11, 16, 10));

        var overview = await service.GetWeeklyOverviewAsync(CurrentWeek);

        Assert.Equal(25, overview.Limit);
        Assert.Equal(15, Member(overview, "Adam").Remaining);
        Assert.Equal(40, Member(overview, "Adam").Percent);
    }

    [Theory]
    [InlineData(0, 20, 0, ProgressStatus.NotStarted)]
    [InlineData(1, 20, 5, ProgressStatus.InProgress)]
    [InlineData(14, 20, 70, ProgressStatus.InProgress)]
    [InlineData(15, 20, 75, ProgressStatus.AlmostDone)]    // exactly 75 %
    [InlineData(19, 20, 95, ProgressStatus.AlmostDone)]
    [InlineData(20, 20, 100, ProgressStatus.Done)]         // exactly the limit
    [InlineData(24, 20, 120, ProgressStatus.Done)]         // over the limit: the percentage exceeds 100
    [InlineData(5, 7, 71, ProgressStatus.InProgress)]      // 71.4 %
    [InlineData(6, 7, 85, ProgressStatus.AlmostDone)]
    [InlineData(149, 200, 74, ProgressStatus.InProgress)]  // 74.5 % is not "almost done" yet
    [InlineData(150, 200, 75, ProgressStatus.AlmostDone)]
    [InlineData(199, 200, 99, ProgressStatus.AlmostDone)]  // 99.5 % must not read as 100 %
    [InlineData(3, 4, 75, ProgressStatus.AlmostDone)]
    [InlineData(1, 1, 100, ProgressStatus.Done)]
    public void PercentAndStatus(int points, int limit, int expectedPercent, ProgressStatus expectedStatus)
    {
        Assert.Equal(expectedPercent, OverviewService.PercentOf(points, limit));
        Assert.Equal(expectedStatus, OverviewService.StatusOf(points, limit));
    }

    [Fact]
    public async Task ThePercentage_ExceedsOneHundred_AndRemainingStopsAtZero()
    {
        var (adam, service) = await CallerAsync();
        var vacuum = await _host.CreateActivityAsync();
        await AddAsync(adam.Id, vacuum, 24, Utc(2026, 11, 16, 10));

        var me = Member(await service.GetWeeklyOverviewAsync(CurrentWeek), "Adam");

        Assert.Equal((120, 0, ProgressStatus.Done), (me.Percent, me.Remaining, me.Status));
    }

    [Fact]
    public async Task TheFamilyTotal_AndTheNumberWhoReachedTheLimit_AreCounted()
    {
        var (adam, service) = await CallerAsync();
        var ema = await UserAsync("Ema");
        var petr = await UserAsync("Petr");
        var vacuum = await _host.CreateActivityAsync();
        await AddAsync(adam.Id, vacuum, 20, Utc(2026, 11, 16, 10)); // exactly the limit
        await AddAsync(ema.Id, vacuum, 24, Utc(2026, 11, 16, 11));  // over it
        await AddAsync(petr.Id, vacuum, 15, Utc(2026, 11, 16, 12)); // almost

        var overview = await service.GetWeeklyOverviewAsync(CurrentWeek);

        Assert.Equal(59, overview.FamilyTotal);
        Assert.Equal(2, overview.MembersDone);
    }

    // ---- who may ask ----

    [Fact]
    public async Task AnyActiveMember_MaySeeTheWholeFamily()
    {
        var jana = await UserAsync("Jana");
        var ema = await UserAsync("Ema");
        var vacuum = await _host.CreateActivityAsync();
        await AddAsync(ema.Id, vacuum, 6, Utc(2026, 11, 16, 10));

        var overview = await _host.CreateOverviewService(jana.Id).GetWeeklyOverviewAsync(CurrentWeek);

        Assert.Equal(6, Member(overview, "Ema").Points);
    }

    [Fact]
    public async Task SignedOut_AndDeactivated_AreRefused()
    {
        var gone = await UserAsync("Karel", active: false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateOverviewService(null).GetWeeklyOverviewAsync(CurrentWeek));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateOverviewService(gone.Id).GetWeeklyOverviewAsync(CurrentWeek));
    }
}
