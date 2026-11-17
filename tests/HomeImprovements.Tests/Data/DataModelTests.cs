using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Tests.Data;

public class DataModelTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 11, 17, 10, 0, 0, DateTimeKind.Utc);
    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task AppSettings_IsSeededWithDefaultLimit()
    {
        await using var db = _database.CreateContext();

        var settings = await db.AppSettings.SingleAsync();

        Assert.Equal(AppSettings.SingletonId, settings.Id);
        Assert.Equal(20, settings.WeeklyLimitStoryPoints);
        Assert.Equal("Europe/Prague", settings.TimeZoneId);
    }

    [Fact]
    public async Task DeletingActivityWithCompletions_IsRestricted()
    {
        var activityId = await CreateCompletionAsync();

        await using var db = _database.CreateContext();
        db.Activities.Remove(await db.Activities.SingleAsync(a => a.Id == activityId));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DeletingUserWithCompletions_IsRestricted()
    {
        await CreateCompletionAsync();

        await using var db = _database.CreateContext();
        db.Users.Remove(await db.Users.SingleAsync());

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DeletingActivityWithoutCompletions_IsAllowed()
    {
        await using var db = _database.CreateContext();
        db.Activities.Add(NewActivity("Bez záznamů"));
        await db.SaveChangesAsync();

        db.Activities.Remove(await db.Activities.SingleAsync());
        await db.SaveChangesAsync();

        Assert.False(await db.Activities.AnyAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task ActivityStoryPointsOutsideRange_IsRejected(int storyPoints)
    {
        await using var db = _database.CreateContext();
        var activity = NewActivity("Neplatná");
        activity.StoryPoints = storyPoints;
        db.Activities.Add(activity);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task DuplicateActivityName_IsRejected()
    {
        await using var db = _database.CreateContext();
        db.Activities.AddRange(NewActivity("Vysávání"), NewActivity("Vysávání"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task InactiveActivity_IsStoredAsInactive()
    {
        await using (var db = _database.CreateContext())
        {
            var activity = NewActivity("Neaktivní");
            activity.IsActive = false;
            db.Activities.Add(activity);
            await db.SaveChangesAsync();
        }

        await using var check = _database.CreateContext();
        Assert.False((await check.Activities.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task DateTimes_AreReadBackAsUtc()
    {
        await CreateCompletionAsync(completedAt: DateTime.SpecifyKind(Now, DateTimeKind.Unspecified));

        await using var db = _database.CreateContext();
        var completion = await db.ActivityCompletions.SingleAsync();

        Assert.Equal(DateTimeKind.Utc, completion.CompletedAtUtc.Kind);
        Assert.Equal(Now, completion.CompletedAtUtc);
        Assert.Equal(DateTimeKind.Utc, completion.CreatedAtUtc.Kind);
    }

    [Fact]
    public async Task LocalDateTime_IsConvertedToUtcOnSave()
    {
        var local = Now.ToLocalTime();
        await CreateCompletionAsync(completedAt: local);

        await using var db = _database.CreateContext();
        var completion = await db.ActivityCompletions.SingleAsync();

        Assert.Equal(Now, completion.CompletedAtUtc);
    }

    private static Activity NewActivity(string name) => new()
    {
        Name = name,
        StoryPoints = 3,
        CreatedAtUtc = Now,
    };

    /// <summary>Creates a user, an activity and one completion. Returns the activity id.</summary>
    private async Task<int> CreateCompletionAsync(DateTime? completedAt = null)
    {
        await using var db = _database.CreateContext();
        var user = new ApplicationUser { UserName = "jana@home.local", DisplayName = "Jana", CreatedAtUtc = Now };
        var activity = NewActivity("Vysávání");
        db.AddRange(user, activity);
        db.ActivityCompletions.Add(new ActivityCompletion
        {
            User = user,
            Activity = activity,
            StoryPoints = activity.StoryPoints,
            CompletedAtUtc = completedAt ?? Now,
            CreatedAtUtc = Now,
        });
        await db.SaveChangesAsync();
        return activity.Id;
    }
}
