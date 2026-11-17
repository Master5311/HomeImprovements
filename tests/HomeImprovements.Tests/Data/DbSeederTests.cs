using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace HomeImprovements.Tests.Data;

public class DbSeederTests : IDisposable
{
    private readonly SqliteTestDatabase _database = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero));

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task EmptyDatabase_GetsStarterActivities()
    {
        await using var db = _database.CreateContext();

        await DbSeeder.SeedStarterActivitiesAsync(db, _time);

        var activities = await db.Activities.OrderBy(a => a.SortOrder).ToListAsync();
        Assert.Equal(DbSeeder.StarterActivities.Count, activities.Count);
        Assert.Equal("Vysávání", activities[0].Name);
        Assert.All(activities, a =>
        {
            Assert.True(a.IsActive);
            Assert.InRange(a.StoryPoints, 1, 100);
            Assert.False(string.IsNullOrEmpty(a.Icon));
            Assert.Equal(_time.GetUtcNow().UtcDateTime, a.CreatedAtUtc);
        });
    }

    [Fact]
    public async Task SeedingTwice_DoesNotDuplicate()
    {
        await using var db = _database.CreateContext();

        await DbSeeder.SeedStarterActivitiesAsync(db, _time);
        await DbSeeder.SeedStarterActivitiesAsync(db, _time);

        Assert.Equal(DbSeeder.StarterActivities.Count, await db.Activities.CountAsync());
    }

    [Fact]
    public async Task ExistingActivities_AreLeftAlone()
    {
        await using var db = _database.CreateContext();
        db.Activities.Add(new HomeImprovements.Web.Domain.Activity { Name = "Vlastní", StoryPoints = 2 });
        await db.SaveChangesAsync();

        await DbSeeder.SeedStarterActivitiesAsync(db, _time);

        Assert.Equal("Vlastní", (await db.Activities.SingleAsync()).Name);
    }
}
