using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeImprovements.Tests.Services;

public class EntryAdminServiceTests : IDisposable
{
    private readonly IdentityTestHost _host = new();
    private int _changes;

    public EntryAdminServiceTests() => _host.Notifier.Changed += () => _changes++;

    public void Dispose() => _host.Dispose();

    // ---- helpers ----

    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0, int s = 0) => new(y, m, d, h, min, s, DateTimeKind.Utc);

    private static DateTime Local(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Unspecified);

    private async Task<(ApplicationUser Admin, EntryAdminService Service)> AdminAsync()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", displayName: "Správce", role: AppRoles.Admin);
        return (admin, _host.CreateEntryAdminService(admin.Id));
    }

    private async Task<ActivityCompletion> StoredAsync(int id)
    {
        await using var db = _host.DbFactory.CreateDbContext();
        return await db.ActivityCompletions.AsNoTracking().SingleAsync(c => c.Id == id);
    }

    private async Task<int> CountAsync()
    {
        await using var db = _host.DbFactory.CreateDbContext();
        return await db.ActivityCompletions.CountAsync();
    }

    private static async Task<DomainException> RefusedAsync(Func<Task> action, string part)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(action);
        Assert.Contains(part, ex.Message);
        return ex;
    }

    // ---- who may use it ----

    [Fact]
    public async Task OnlyAnActiveAdmin_MayUseIt()
    {
        var (admin, adminService) = await AdminAsync();
        var member = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(member.Id, vacuum, 3, Utc(2026, 11, 16, 9));
        var entry = (await adminService.QueryAsync()).Items.Single();
        var request = new SaveEntryRequest(member.Id, vacuum, 3, Local(2026, 11, 16, 10), entry.Version);

        foreach (var service in new[]
                 {
                     _host.CreateEntryAdminService(member.Id, cookieSaysAdmin: true), // a member with a forged "admin" claim
                     _host.CreateEntryAdminService(null),
                 })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.QueryAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetChoicesAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.AddAsync(request with { Version = null }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateAsync(id, request));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeleteAsync(id, entry.Version));
        }

        Assert.Equal(3, (await StoredAsync(id)).StoryPoints);
        Assert.NotNull(admin);
    }

    [Fact]
    public async Task ADemotedAdmin_WithAStaleCookie_IsRefused()
    {
        var (admin, _) = await AdminAsync();
        await using (var scope = _host.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.RemoveFromRoleAsync((await users.FindByIdAsync(admin.Id))!, AppRoles.Admin);
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateEntryAdminService(admin.Id).QueryAsync());
    }

    // ---- reading ----

    [Fact]
    public async Task TheList_ShowsEveryonesEntries_NewestFirst_WithNamesAndFlags()
    {
        var (admin, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var karel = await _host.CreateUserAsync("karel@home.local", displayName: "Karel", isActive: false);
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);
        var old = await _host.CreateActivityAsync("Stará", 2, isActive: false);

        await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7), createdAtUtc: Utc(2026, 11, 17, 7));                               // normal
        await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 16, 9), createdAtUtc: Utc(2026, 11, 17, 6));                               // backdated
        await _host.AddEntryAsync(karel.Id, old, 2, Utc(2026, 11, 10, 9), createdAtUtc: Utc(2026, 11, 10, 9), changedByAdmin: true, modifiedByUserId: admin.Id);

        var page = await service.QueryAsync();

        Assert.Equal(3, page.Total);
        Assert.Equal(["Jana", "Jana", "Karel"], page.Items.Select(e => e.UserName));
        Assert.Equal([false, true, false], page.Items.Select(e => e.IsBackdated));
        Assert.Equal([null, null, "Správce"], page.Items.Select(e => e.ModifiedByName));
        var last = page.Items[2];
        Assert.False(last.UserActive);                // entries of a deactivated member and of an inactive activity are still listed
        Assert.False(last.ActivityActive);
        Assert.Equal("Stará", last.ActivityName);
        Assert.NotNull(last.ModifiedAtUtc);
    }

    [Fact]
    public async Task Paging_GivesPagesOfTheRequestedSize_AndKeepsThePageInRange()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();
        for (var i = 0; i < 5; i++) await _host.AddEntryAsync(jana.Id, vacuum, i + 1, Utc(2026, 11, 10 + i, 9));

        var first = await service.QueryAsync(page: 1, pageSize: 2);
        var last = await service.QueryAsync(page: 3, pageSize: 2);
        var tooFar = await service.QueryAsync(page: 99, pageSize: 2);
        var tooLow = await service.QueryAsync(page: 0, pageSize: 2);

        Assert.Equal((5, 3, 2), (first.Total, first.PageCount, first.Items.Count));
        Assert.Equal([5, 4], first.Items.Select(e => e.StoryPoints)); // newest first
        Assert.Equal([1], last.Items.Select(e => e.StoryPoints));
        Assert.Equal(3, tooFar.Page);
        Assert.Equal(1, tooLow.Page);
        Assert.Equal(100, (await service.QueryAsync(pageSize: 100000)).PageSize);
        Assert.Equal(1, (await service.QueryAsync(pageSize: 0)).PageSize);
    }

    [Fact]
    public async Task Filters_ByMember_ByActivity_AndByDateRange_CanBeCombined()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var petr = await _host.CreateUserAsync("petr@home.local", displayName: "Petr");
        var vacuum = await _host.CreateActivityAsync("Vysávání");
        var dishes = await _host.CreateActivityAsync("Mytí nádobí");
        await _host.AddEntryAsync(jana.Id, vacuum, 1, Utc(2026, 11, 8, 22, 59, 59));  // Sunday 23:59:59 local: before the range
        await _host.AddEntryAsync(jana.Id, vacuum, 2, Utc(2026, 11, 8, 23, 0, 0));    // Monday 00:00:00 local: first moment
        await _host.AddEntryAsync(jana.Id, dishes, 4, Utc(2026, 11, 11, 22, 59, 59)); // Wednesday 23:59:59 local: last moment
        await _host.AddEntryAsync(jana.Id, vacuum, 8, Utc(2026, 11, 11, 23, 0, 0));   // Thursday 00:00:00 local: after
        await _host.AddEntryAsync(petr.Id, vacuum, 16, Utc(2026, 11, 10, 9));

        var range = new EntryFilter(From: new DateOnly(2026, 11, 9), To: new DateOnly(2026, 11, 11));
        Assert.Equal([2, 4, 16], (await service.QueryAsync(range)).Items.Select(e => e.StoryPoints).Order());
        Assert.Equal([2, 4], (await service.QueryAsync(range with { UserId = jana.Id })).Items.Select(e => e.StoryPoints).Order());
        Assert.Equal([2, 16], (await service.QueryAsync(range with { ActivityId = vacuum })).Items.Select(e => e.StoryPoints).Order());
        Assert.Equal([2], (await service.QueryAsync(range with { UserId = jana.Id, ActivityId = vacuum })).Items.Select(e => e.StoryPoints));
        Assert.Equal(5, (await service.QueryAsync()).Total);
    }

    [Fact]
    public async Task TheChoices_ListAllMembersAndActivities_InactiveOnesToo()
    {
        var (_, service) = await AdminAsync();
        await _host.CreateUserAsync("cech@home.local", displayName: "Čech");
        await _host.CreateUserAsync("adam@home.local", displayName: "Adam", isActive: false);
        await _host.CreateActivityAsync("Druhá", 2);
        await _host.CreateActivityAsync("Neaktivní", 1, isActive: false);

        var choices = await service.GetChoicesAsync();

        Assert.Equal(["Adam", "Čech", "Správce"], choices.Users.Select(u => u.Name));
        Assert.False(choices.Users[0].IsActive);
        Assert.Equal(["Druhá", "Neaktivní"], choices.Activities.Select(a => a.Name));
        Assert.False(choices.Activities[1].IsActive);
    }

    // ---- adding ----

    [Fact]
    public async Task Adding_StoresTheEntry_AsChangedByTheAdmin_AndTellsTheOverview()
    {
        var (admin, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);

        var added = await service.AddAsync(new SaveEntryRequest(jana.Id, vacuum, 5, Local(2026, 11, 16, 14, 30))); // a Monday, winter time

        var stored = await StoredAsync(added.Id);
        Assert.Equal(jana.Id, stored.UserId);
        Assert.Equal(5, stored.StoryPoints);                                          // the admin may differ from the activity's 3
        Assert.Equal(Utc(2026, 11, 16, 13, 30), stored.CompletedAtUtc);                // 14:30 local is 13:30 UTC
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, stored.CreatedAtUtc);
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, stored.ModifiedAtUtc);
        Assert.Equal(admin.Id, stored.ModifiedByUserId);
        Assert.NotEqual(Guid.Empty, stored.Version);
        Assert.Equal(("Jana", "Správce", true), (added.UserName, added.ModifiedByName, added.IsBackdated));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task TheNote_IsTrimmed_ShownToTheMember_AndCanBeCleared()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);

        var added = await service.AddAsync(new SaveEntryRequest(jana.Id, vacuum, 3, Local(2026, 11, 16, 14, 30), Note: "  Pěkně vyluxováno  "));
        Assert.Equal("Pěkně vyluxováno", added.Note);

        var history = await _host.CreateCompletionService(jana.Id).GetMyHistoryAsync();
        Assert.Equal("Pěkně vyluxováno", history.Weeks.Single().Entries.Single().Note);

        var cleared = await service.UpdateAsync(added.Id, new SaveEntryRequest(jana.Id, vacuum, 3, Local(2026, 11, 16, 14, 30), added.Version, "   "));
        Assert.Null(cleared.Note);
    }

    [Fact]
    public async Task ANoteOver100Characters_IsRefused()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);

        await Assert.ThrowsAsync<DomainException>(() =>
            service.AddAsync(new SaveEntryRequest(jana.Id, vacuum, 3, Local(2026, 11, 16, 14, 30), Note: new string('x', 101))));
        await service.AddAsync(new SaveEntryRequest(jana.Id, vacuum, 3, Local(2026, 11, 16, 14, 30), Note: new string('x', 100)));
    }

    [Fact]
    public async Task AnAddedEntry_CountsInTheMembersWeek()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);

        await service.AddAsync(new SaveEntryRequest(jana.Id, vacuum, 3, Local(2026, 11, 16, 14, 30)));

        Assert.Equal(3, (await _host.CreateCompletionService(jana.Id).GetRecordingContextAsync()).WeekPoints);
    }

    [Fact]
    public async Task AnInactiveActivity_CanBeUsedForABackfill()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var old = await _host.CreateActivityAsync("Stará", 2, isActive: false);

        await service.AddAsync(new SaveEntryRequest(jana.Id, old, 2, Local(2026, 11, 10, 9)));

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task Adding_RefusesWhatDoesNotMakeSense_AndStoresNothing()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var karel = await _host.CreateUserAsync("karel@home.local", isActive: false);
        var vacuum = await _host.CreateActivityAsync();
        var fine = Local(2026, 11, 16, 9);

        await RefusedAsync(() => service.AddAsync(new("no-such-user", vacuum, 3, fine)), "Uživatel nebyl nalezen");
        await RefusedAsync(() => service.AddAsync(new(karel.Id, vacuum, 3, fine)), "deaktivovanému uživateli");
        await RefusedAsync(() => service.AddAsync(new(jana.Id, 9999, 3, fine)), "Činnost nebyla nalezena");
        await RefusedAsync(() => service.AddAsync(new(jana.Id, vacuum, 0, fine)), "od 1 do 100");
        await RefusedAsync(() => service.AddAsync(new(jana.Id, vacuum, 101, fine)), "od 1 do 100");
        await RefusedAsync(() => service.AddAsync(new(jana.Id, vacuum, 3, Local(2026, 11, 17, 10, 5))), "v budoucnosti"); // now is 09:00 local
        await RefusedAsync(() => service.AddAsync(new(jana.Id, vacuum, 3, Local(1999, 12, 31, 12))), "příliš vzdálené");

        Assert.Equal(0, await CountAsync());
        Assert.Equal(0, _changes);
    }

    [Fact]
    public async Task ATimeAMomentAhead_IsAccepted_ButNotMore()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();

        await service.AddAsync(new(jana.Id, vacuum, 3, Local(2026, 11, 17, 9, 0))); // exactly now (09:00 local)
        await RefusedAsync(() => service.AddAsync(new(jana.Id, vacuum, 3, Local(2026, 11, 17, 9, 2))), "v budoucnosti");
    }

    // ---- editing ----

    [Fact]
    public async Task Editing_ChangesMemberActivityPointsAndTime_AndMarksItChanged()
    {
        var (admin, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var petr = await _host.CreateUserAsync("petr@home.local", displayName: "Petr");
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);
        var dishes = await _host.CreateActivityAsync("Mytí nádobí", 2);
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7), createdAtUtc: Utc(2026, 11, 17, 7));
        var before = (await service.QueryAsync()).Items.Single();
        _host.Time.Advance(TimeSpan.FromMinutes(10));

        var updated = await service.UpdateAsync(id, new SaveEntryRequest(petr.Id, dishes, 7, Local(2026, 11, 10, 18, 15), before.Version));

        var stored = await StoredAsync(id);
        Assert.Equal((petr.Id, dishes, 7), (stored.UserId, stored.ActivityId, stored.StoryPoints));
        Assert.Equal(Utc(2026, 11, 10, 17, 15), stored.CompletedAtUtc);
        Assert.Equal(Utc(2026, 11, 17, 7), stored.CreatedAtUtc);                              // the recording time never changes
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, stored.ModifiedAtUtc);
        Assert.Equal(admin.Id, stored.ModifiedByUserId);
        Assert.NotEqual(before.Version, stored.Version);
        Assert.Equal(("Petr", "Správce", true), (updated.UserName, updated.ModifiedByName, updated.IsBackdated));
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task Editing_MovesThePointsBetweenMembersAndWeeks_InTheOverview()
    {
        var (_, service) = await AdminAsync();
        // Created before last week, so they are listed in that week too (members who joined later are not).
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana", createdAtUtc: Utc(2026, 11, 1));
        var petr = await _host.CreateUserAsync("petr@home.local", displayName: "Petr", createdAtUtc: Utc(2026, 11, 1));
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7));
        var overview = _host.CreateOverviewService(jana.Id);
        var week47 = WeekCalculator.GetWeek(2026, 47, "Europe/Prague");
        var week46 = WeekCalculator.GetWeek(2026, 46, "Europe/Prague");
        var entry = (await service.QueryAsync()).Items.Single();

        await service.UpdateAsync(id, new SaveEntryRequest(petr.Id, vacuum, 4, Local(2026, 11, 11, 10), entry.Version));

        int Points(WeeklyOverview o, string name) => o.Members.Single(m => m.DisplayName == name).Points;
        var current = await overview.GetWeeklyOverviewAsync(week47);
        var previous = await overview.GetWeeklyOverviewAsync(week46);
        Assert.Equal((0, 0), (Points(current, "Jana"), Points(current, "Petr")));
        Assert.Equal((0, 4), (Points(previous, "Jana"), Points(previous, "Petr")));
    }

    [Fact]
    public async Task AnEntryOfADeactivatedMember_CanBeCorrected_ButNotGivenToADeactivatedOne()
    {
        var (_, service) = await AdminAsync();
        var karel = await _host.CreateUserAsync("karel@home.local", displayName: "Karel", isActive: false);
        var otherGone = await _host.CreateUserAsync("ema@home.local", displayName: "Ema", isActive: false);
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(karel.Id, vacuum, 3, Utc(2026, 11, 10, 9));
        var entry = (await service.QueryAsync()).Items.Single();

        await RefusedAsync(
            () => service.UpdateAsync(id, new(otherGone.Id, vacuum, 3, Local(2026, 11, 10, 10), entry.Version)),
            "deaktivovanému uživateli");

        var fixedUp = await service.UpdateAsync(id, new(karel.Id, vacuum, 5, Local(2026, 11, 10, 10), entry.Version)); // same owner: fine
        Assert.Equal(5, fixedUp.StoryPoints);
    }

    [Fact]
    public async Task AnEditFromAStaleVersion_IsRefused_AndNothingChanges()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7));
        var seenByBoth = (await service.QueryAsync()).Items.Single();

        await service.UpdateAsync(id, new(jana.Id, vacuum, 4, Local(2026, 11, 17, 8), seenByBoth.Version)); // the first admin saves
        _changes = 0;

        var ex = await RefusedAsync(
            () => service.UpdateAsync(id, new(jana.Id, vacuum, 9, Local(2026, 11, 17, 8), seenByBoth.Version)), // the second one, from the old version
            "mezitím změněn");

        Assert.Equal(EntryAdminService.ChangedMeanwhileMessage, ex.Message);
        Assert.Equal(4, (await StoredAsync(id)).StoryPoints);                                                    // the first admin's change survived
        Assert.Equal(0, _changes);

        // After loading the entry again the second admin can save.
        var fresh = (await service.QueryAsync()).Items.Single();
        await service.UpdateAsync(id, new(jana.Id, vacuum, 9, Local(2026, 11, 17, 8), fresh.Version));
        Assert.Equal(9, (await StoredAsync(id)).StoryPoints);
    }

    [Fact]
    public async Task AnEntryDeletedMeanwhile_IsReportedTheSameWay()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7));
        var entry = (await service.QueryAsync()).Items.Single();
        await service.DeleteAsync(id, entry.Version);

        await RefusedAsync(() => service.UpdateAsync(id, new(jana.Id, vacuum, 4, Local(2026, 11, 17, 8), entry.Version)), "mezitím změněn nebo smazán");
        await RefusedAsync(() => service.DeleteAsync(id, entry.Version), "mezitím změněn nebo smazán");
    }

    [Fact]
    public async Task Editing_WithoutTheVersionTheAdminSaw_IsAProgrammingError()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7));

        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(id, new(jana.Id, vacuum, 4, Local(2026, 11, 17, 8), Version: null)));
    }

    [Fact]
    public async Task ARefusedEdit_ChangesNothing_AndTellsNobody()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7));
        var entry = (await service.QueryAsync()).Items.Single();

        await RefusedAsync(() => service.UpdateAsync(id, new(jana.Id, vacuum, 500, Local(2026, 11, 17, 8), entry.Version)), "od 1 do 100");

        var stored = await StoredAsync(id);
        Assert.Equal((3, entry.Version, null), (stored.StoryPoints, stored.Version, stored.ModifiedAtUtc));
        Assert.Equal(0, _changes);
    }

    // ---- deleting ----

    [Fact]
    public async Task Deleting_RemovesTheEntry_AndTheOverviewTotalDrops()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var vacuum = await _host.CreateActivityAsync("Vysávání", 3);
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7));
        var entry = (await service.QueryAsync()).Items.Single();
        var completion = _host.CreateCompletionService(jana.Id);
        Assert.Equal(3, (await completion.GetRecordingContextAsync()).WeekPoints);
        _changes = 0;

        await service.DeleteAsync(id, entry.Version);

        Assert.Equal(0, await CountAsync());
        Assert.Equal(0, (await completion.GetRecordingContextAsync()).WeekPoints);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task Deleting_FromAStaleVersion_IsRefused()
    {
        var (_, service) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(jana.Id, vacuum, 3, Utc(2026, 11, 17, 7));
        var seen = (await service.QueryAsync()).Items.Single();
        await service.UpdateAsync(id, new(jana.Id, vacuum, 4, Local(2026, 11, 17, 8), seen.Version));

        await RefusedAsync(() => service.DeleteAsync(id, seen.Version), "mezitím změněn");

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task AnAdmin_MayDeleteAnyMembersEntry_EvenOfADeactivatedMember()
    {
        var (_, service) = await AdminAsync();
        var karel = await _host.CreateUserAsync("karel@home.local", isActive: false);
        var vacuum = await _host.CreateActivityAsync();
        var id = await _host.AddEntryAsync(karel.Id, vacuum, 3, Utc(2026, 11, 10, 9));
        var entry = (await service.QueryAsync()).Items.Single();

        await service.DeleteAsync(id, entry.Version);

        Assert.Equal(0, await CountAsync());
    }
}
