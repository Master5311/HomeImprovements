using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Tests.Services;

/// <summary>Taking back one's own entry: only on the day it was recorded, only one's own, not after an admin changed it.</summary>
public class CompletionUndoTests : IDisposable
{
    private const string Prague = "Europe/Prague";

    private readonly IdentityTestHost _host = new();
    private int _changes;

    public CompletionUndoTests() => _host.Notifier.Changed += () => _changes++;

    public void Dispose() => _host.Dispose();

    // ---- helpers ----

    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0, int s = 0) => new(y, m, d, h, min, s, DateTimeKind.Utc);

    private void SetNow(DateTime utc) => _host.Time.SetUtcNow(new DateTimeOffset(utc));

    private async Task<(ApplicationUser User, CompletionService Service, int ActivityId)> MemberAsync(string email = "jana@home.local")
    {
        var user = await _host.CreateUserAsync(email);
        var activity = await _host.CreateActivityAsync("Vysávání", 3);
        return (user, _host.CreateCompletionService(user.Id), activity);
    }

    private async Task<int> EntryCountAsync()
    {
        await using var db = _host.DbFactory.CreateDbContext();
        return await db.ActivityCompletions.CountAsync();
    }

    // ---- the rule ----

    [Fact]
    public async Task AnEntryRecordedToday_CanBeUndone_AndIsGone()
    {
        var (_, service, vacuum) = await MemberAsync();
        var result = await service.RecordAsync(vacuum);
        _changes = 0;

        await service.UndoAsync(result.Completion.Id);

        Assert.Equal(0, await EntryCountAsync());
        Assert.Equal(1, _changes); // the overview is told
        Assert.Equal(0, (await service.GetRecordingContextAsync()).WeekPoints); // and the week total is back
    }

    [Fact]
    public async Task AnEntryBackdatedToMonday_ButRecordedToday_CanStillBeUndoneToday()
    {
        var (_, service, vacuum) = await MemberAsync();
        var result = await service.RecordAsync(vacuum, new DateOnly(2026, 11, 16)); // Monday, recorded on Tuesday

        await service.UndoAsync(result.Completion.Id);

        Assert.Equal(0, await EntryCountAsync());
    }

    [Fact]
    public async Task AnEntryRecordedYesterday_CanNotBeUndone_AndStaysUntouched()
    {
        var (user, service, vacuum) = await MemberAsync();
        var id = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 16, 9), createdAtUtc: Utc(2026, 11, 16, 9));

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.UndoAsync(id));

        Assert.Equal(CompletionService.NotUndoableTodayMessage, ex.Message);
        Assert.Equal(1, await EntryCountAsync());
        Assert.Equal(0, _changes);
    }

    [Fact]
    public async Task TheDayEndsAtLocalMidnight_NotAtMidnightUtc()
    {
        var (user, service, vacuum) = await MemberAsync();
        // Recorded Tuesday 23:30 in Prague (22:30 UTC).
        var id = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 17, 22, 30), createdAtUtc: Utc(2026, 11, 17, 22, 30));

        SetNow(Utc(2026, 11, 17, 22, 59, 59)); // Tuesday 23:59:59 local: still the same day
        Assert.True((await service.GetMyRecentAsync()).Single().CanUndo);

        SetNow(Utc(2026, 11, 17, 23, 0, 0)); // Wednesday 00:00:00 local
        Assert.False((await service.GetMyRecentAsync()).Single().CanUndo);
        await Assert.ThrowsAsync<DomainException>(() => service.UndoAsync(id));
    }

    [Fact]
    public async Task TheDayIsTheLocalOne_SoTheSameUtcDateCanBeTwoDifferentDays()
    {
        var (user, service, vacuum) = await MemberAsync();
        // Recorded Tuesday 22:00 in Prague (21:00 UTC). At 23:30 UTC it is already 00:30 on Wednesday in Prague: not the same day.
        var id = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 17, 21), createdAtUtc: Utc(2026, 11, 17, 21));
        SetNow(Utc(2026, 11, 17, 23, 30));
        Assert.False((await service.GetMyRecentAsync()).Single().CanUndo);

        // An entry recorded at 00:10 on Wednesday in Prague (23:10 UTC on Tuesday) is from the same local day as "now".
        var fresh = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 17, 23, 10), createdAtUtc: Utc(2026, 11, 17, 23, 10));
        await service.UndoAsync(fresh);
        await Assert.ThrowsAsync<DomainException>(() => service.UndoAsync(id));
    }

    [Fact]
    public async Task OnTheDayTheClocksGoForward_TheDayIsStillOneDay()
    {
        var (user, service, vacuum) = await MemberAsync();
        // Sunday 29 March 2026 is 23 hours long. Recorded 00:30 local (Saturday 23:30 UTC), now 23:30 local (21:30 UTC).
        var id = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 3, 28, 23, 30), createdAtUtc: Utc(2026, 3, 28, 23, 30));
        SetNow(Utc(2026, 3, 29, 21, 30));

        await service.UndoAsync(id);

        Assert.Equal(0, await EntryCountAsync());
    }

    [Fact]
    public async Task TheTimeZoneFromTheSettings_DecidesWhereTheDayEnds()
    {
        await _host.ConfigureAsync(timeZoneId: "UTC");
        var (user, service, vacuum) = await MemberAsync();
        var id = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 17, 7), createdAtUtc: Utc(2026, 11, 17, 7));
        SetNow(Utc(2026, 11, 17, 23, 30)); // 00:30 on Wednesday in Prague, but still Tuesday in UTC

        await service.UndoAsync(id);

        Assert.Equal(0, await EntryCountAsync());
    }

    // ---- whose entry ----

    [Fact]
    public async Task AnotherMembersEntry_IsReportedAsNotFound_AndStays()
    {
        var (_, service, vacuum) = await MemberAsync();
        var petr = await _host.CreateUserAsync("petr@home.local");
        var petrsEntry = await _host.AddEntryAsync(petr.Id, vacuum, 3, Utc(2026, 11, 17, 7), createdAtUtc: Utc(2026, 11, 17, 7));

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.UndoAsync(petrsEntry)); // Jana tries

        Assert.Equal("Záznam nebyl nalezen.", ex.Message); // the same answer as for an id that does not exist
        Assert.Equal(1, await EntryCountAsync());
    }

    [Fact]
    public async Task AnUnknownEntry_IsNotFound()
    {
        var (_, service, _) = await MemberAsync();

        await Assert.ThrowsAsync<DomainException>(() => service.UndoAsync(98765));
    }

    [Fact]
    public async Task AnAdmin_CanNotUndoSomebodyElsesEntry_AsAMember_Either()
    {
        var (_, _, vacuum) = await MemberAsync();
        var admin = await _host.CreateUserAsync("admin@home.local", role: AppRoles.Admin);
        var janas = await _host.AddEntryAsync((await _host.CreateUserAsync("ema@home.local")).Id, vacuum, 3, Utc(2026, 11, 17, 7), createdAtUtc: Utc(2026, 11, 17, 7));

        await Assert.ThrowsAsync<DomainException>(() => _host.CreateCompletionService(admin.Id).UndoAsync(janas));

        Assert.Equal(1, await EntryCountAsync()); // an admin has the admin page for that
    }

    // ---- entries the admin has changed ----

    [Fact]
    public async Task AnEntryAnAdminChanged_CanNotBeUndoneByItsOwner_EvenToday()
    {
        var (user, service, vacuum) = await MemberAsync();
        var id = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 17, 7), createdAtUtc: Utc(2026, 11, 17, 7), changedByAdmin: true);

        Assert.False((await service.GetMyRecentAsync()).Single().CanUndo);
        var ex = await Assert.ThrowsAsync<DomainException>(() => service.UndoAsync(id));

        Assert.Equal(CompletionService.NotUndoableAdminMessage, ex.Message);
        Assert.Equal(1, await EntryCountAsync());
    }

    // ---- who may call ----

    [Fact]
    public async Task SignedOut_AndDeactivated_CanNotUndo()
    {
        var (user, _, vacuum) = await MemberAsync();
        var id = await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 17, 7), createdAtUtc: Utc(2026, 11, 17, 7));
        var gone = await _host.CreateUserAsync("karel@home.local", isActive: false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateCompletionService(null).UndoAsync(id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateCompletionService(gone.Id).UndoAsync(id));
        Assert.Equal(1, await EntryCountAsync());
    }

    // ---- the flag the lists show ----

    [Fact]
    public async Task TheRecentList_MarksWhichEntriesCanStillBeUndone()
    {
        var (user, service, vacuum) = await MemberAsync();
        await _host.AddEntryAsync(user.Id, vacuum, 3, Utc(2026, 11, 16, 9), createdAtUtc: Utc(2026, 11, 16, 9));  // yesterday
        await service.RecordAsync(vacuum);                                                                           // today

        var recent = await service.GetMyRecentAsync();

        Assert.Equal([true, false], recent.Select(r => r.CanUndo)); // newest recorded first
    }

    [Theory]
    [InlineData(2026, 11, 17, 6, 2026, 11, 17, 20, false, true)]     // same local day
    [InlineData(2026, 11, 16, 6, 2026, 11, 17, 7, false, false)]     // the day before
    [InlineData(2026, 11, 17, 6, 2026, 11, 17, 20, true, false)]     // changed by an admin
    public void TheRule_AsAFunction(int cy, int cm, int cd, int ch, int ny, int nm, int nd, int nh, bool admin, bool expected)
    {
        var created = Utc(cy, cm, cd, ch);
        var now = new DateTimeOffset(Utc(ny, nm, nd, nh));

        Assert.Equal(expected, CompletionService.CanUndo(created, admin, now, Prague));
    }
}
