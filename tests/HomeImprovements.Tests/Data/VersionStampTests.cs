using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Tests.Data;

/// <summary>The version stamp: every save of an activity or an entry gets a new version, and a save from an old version is refused.</summary>
public class VersionStampTests : IDisposable
{
    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static readonly DateTime Now = new(2026, 11, 17, 8, 0, 0, DateTimeKind.Utc);

    private async Task<(string UserId, int ActivityId, int EntryId)> SeedAsync()
    {
        await using var db = _database.CreateContext();
        var user = new ApplicationUser { UserName = "jana@home.local", DisplayName = "Jana", CreatedAtUtc = Now };
        var activity = new Activity { Name = "Vysávání", StoryPoints = 3, CreatedAtUtc = Now };
        var entry = new ActivityCompletion { User = user, Activity = activity, StoryPoints = 3, CompletedAtUtc = Now, CreatedAtUtc = Now };
        db.ActivityCompletions.Add(entry);
        await db.SaveChangesAsync();
        return (user.Id, activity.Id, entry.Id);
    }

    [Fact]
    public async Task NewActivitiesAndEntries_GetAVersion()
    {
        var (_, activityId, entryId) = await SeedAsync();

        await using var db = _database.CreateContext();
        Assert.NotEqual(Guid.Empty, (await db.Activities.SingleAsync(a => a.Id == activityId)).Version);
        Assert.NotEqual(Guid.Empty, (await db.ActivityCompletions.SingleAsync(c => c.Id == entryId)).Version);
    }

    [Fact]
    public async Task EverySave_GivesANewVersion_ButSavingWithoutChangesDoesNot()
    {
        var (_, activityId, entryId) = await SeedAsync();

        await using var db = _database.CreateContext();
        var entry = await db.ActivityCompletions.SingleAsync(c => c.Id == entryId);
        var v1 = entry.Version;

        await db.SaveChangesAsync(); // nothing changed
        Assert.Equal(v1, entry.Version);

        entry.StoryPoints = 4;
        await db.SaveChangesAsync();
        var v2 = entry.Version;
        entry.StoryPoints = 5;
        await db.SaveChangesAsync();

        Assert.NotEqual(v1, v2);
        Assert.NotEqual(v2, entry.Version);

        var activity = await db.Activities.SingleAsync(a => a.Id == activityId);
        var a1 = activity.Version;
        activity.Name = "Luxování";
        await db.SaveChangesAsync();
        Assert.NotEqual(a1, activity.Version);
    }

    [Fact]
    public async Task ASaveFromAnOldVersion_IsRefusedByTheDatabase_ForUpdatesAndDeletes()
    {
        var (_, _, entryId) = await SeedAsync();

        await using var first = _database.CreateContext();
        await using var second = _database.CreateContext();
        var a = await first.ActivityCompletions.SingleAsync(c => c.Id == entryId);
        var b = await second.ActivityCompletions.SingleAsync(c => c.Id == entryId); // both loaded the same version

        a.StoryPoints = 10;
        await first.SaveChangesAsync();                                              // the first one saves

        b.StoryPoints = 20;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

        await using var third = _database.CreateContext();
        var c = await third.ActivityCompletions.SingleAsync(x => x.Id == entryId);
        Assert.Equal(10, c.StoryPoints);                                              // the first change was not overwritten

        // The same for a delete from the stale copy.
        second.ChangeTracker.Clear();
        var stale = await second.ActivityCompletions.SingleAsync(x => x.Id == entryId);
        c.StoryPoints = 11;
        await third.SaveChangesAsync();
        second.ActivityCompletions.Remove(stale);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task ReadingWithoutTracking_DoesNotChangeTheVersion()
    {
        var (_, _, entryId) = await SeedAsync();
        await using var db = _database.CreateContext();
        var before = (await db.ActivityCompletions.AsNoTracking().SingleAsync(c => c.Id == entryId)).Version;

        await db.SaveChangesAsync();

        Assert.Equal(before, (await db.ActivityCompletions.AsNoTracking().SingleAsync(c => c.Id == entryId)).Version);
    }
}

public class ActivityVersionTests : IDisposable
{
    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private async Task<ActivityService> AdminServiceAsync()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", role: AppRoles.Admin);
        return _host.CreateActivityService(admin.Id);
    }

    private static ActivityInput Input(string name = "Vysávání", int points = 3) => new(name, null, points, "CleaningServices", null);

    [Fact]
    public async Task TheListShowsTheVersion_AndEverySaveChangesIt()
    {
        var service = await AdminServiceAsync();
        var created = await service.CreateAsync(Input());
        Assert.NotEqual(Guid.Empty, created.Version);

        var updated = await service.UpdateAsync(created.Id, Input(points: 5), created.Version);

        Assert.NotEqual(created.Version, updated.Version);
        Assert.Equal(updated.Version, (await service.GetAllAsync()).Single().Version);
    }

    [Fact]
    public async Task AnEditFromTheCurrentVersion_Works_AnEditFromAnOldOne_IsRefused()
    {
        var service = await AdminServiceAsync();
        var created = await service.CreateAsync(Input());
        var seenByBoth = created.Version;

        await service.UpdateAsync(created.Id, Input(points: 4), seenByBoth);   // the first admin saves

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.UpdateAsync(created.Id, Input(points: 9), seenByBoth)); // the second one
        Assert.Contains("mezitím změněna", ex.Message);
        Assert.Equal(4, (await service.GetAllAsync()).Single().StoryPoints); // the first change survived
    }

    [Fact]
    public async Task WithoutAVersion_TheOldBehaviourRemains()
    {
        var service = await AdminServiceAsync();
        var created = await service.CreateAsync(Input());

        await service.UpdateAsync(created.Id, Input(points: 4));
        await service.UpdateAsync(created.Id, Input(points: 5));

        Assert.Equal(5, (await service.GetAllAsync()).Single().StoryPoints);
    }

    [Fact]
    public async Task ReorderingChangesTheVersionOfTheMovedActivities_SoAnOpenEditDialogIsNoticed()
    {
        var service = await AdminServiceAsync();
        var a = await service.CreateAsync(Input("A"));
        var b = await service.CreateAsync(Input("B"));

        await service.MoveAsync(b.Id, up: true, includeInactive: true);

        await Assert.ThrowsAsync<DomainException>(() => service.UpdateAsync(b.Id, Input("B", 7), b.Version));
        Assert.NotNull(a);
    }

    [Fact]
    public async Task AnActivityDeletedMeanwhile_IsReported()
    {
        var service = await AdminServiceAsync();
        var created = await service.CreateAsync(Input());
        await service.DeleteAsync(created.Id);

        await Assert.ThrowsAsync<DomainException>(() => service.UpdateAsync(created.Id, Input(points: 9), created.Version));
    }
}
