using HomeImprovements.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace HomeImprovements.Tests.Infrastructure;

/// <summary>
/// The application's real Identity configuration (password policy, sign-in manager, claims factory)
/// running on an in-memory SQLite database.
/// </summary>
public sealed class IdentityTestHost : IDisposable
{
    private readonly SqliteTestDatabase _database = new();
    private readonly ServiceProvider _root;

    /// <summary>Shared by every service the host creates, so tests can see who was told about a change.</summary>
    public OverviewNotifier Notifier { get; } = new(NullLogger<OverviewNotifier>.Instance);

    public MutableTimeProvider Time { get; } = new(new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero));

    public IdentityTestHost()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Time);
        services.AddScoped(_ => _database.CreateContext());
        services.AddHttpContextAccessor();
        services.AddAuthentication().AddIdentityCookies();
        services.AddHomeImprovementsIdentity();
        _root = services.BuildServiceProvider();
    }

    /// <summary>A new scope, like one request or one Blazor circuit.</summary>
    public AsyncServiceScope CreateScope() => _root.CreateAsyncScope();

    public IServiceScopeFactory ScopeFactory => _root.GetRequiredService<IServiceScopeFactory>();

    /// <summary>Creates contexts on the same in-memory database, like IDbContextFactory in the app.</summary>
    public IDbContextFactory<ApplicationDbContext> DbFactory => new TestDbContextFactory(_database);

    /// <summary>The activity service acting as the given user. Null means nobody is signed in.</summary>
    public ActivityService CreateActivityService(string? actingUserId, bool cookieSaysAdmin = true)
    {
        var user = actingUserId is null ? null : new CurrentUser(actingUserId, "Test", cookieSaysAdmin);
        return new ActivityService(DbFactory, new AdminGuard(new FakeCurrentUser(user)), Time);
    }

    public OneOffTaskService CreateOneOffTaskService(string? actingUserId, bool cookieSaysAdmin = true)
    {
        var user = actingUserId is null ? null : new CurrentUser(actingUserId, "Test", cookieSaysAdmin);
        return new OneOffTaskService(DbFactory, new AdminGuard(new FakeCurrentUser(user)), Time, Notifier);
    }

    private readonly MemoryCache _settingsCache = new(new MemoryCacheOptions());

    /// <summary>The completion service acting as the given user. Null means nobody is signed in.</summary>
    public CompletionService CreateCompletionService(string? actingUserId)
    {
        var user = actingUserId is null ? null : new CurrentUser(actingUserId, "Test", IsAdmin: false);
        var guard = new AdminGuard(new FakeCurrentUser(user));
        return new CompletionService(DbFactory, guard, new SettingsService(DbFactory, guard, _settingsCache, Notifier), Time, Notifier,
            NullLogger<CompletionService>.Instance);
    }

    /// <summary>The admin entry service acting as the given user. Null means nobody is signed in.</summary>
    public EntryAdminService CreateEntryAdminService(string? actingUserId, bool cookieSaysAdmin = true)
    {
        var user = actingUserId is null ? null : new CurrentUser(actingUserId, "Test", cookieSaysAdmin);
        var guard = new AdminGuard(new FakeCurrentUser(user));
        return new EntryAdminService(
            DbFactory, guard, new SettingsService(DbFactory, guard, _settingsCache, Notifier), Time, Notifier,
            NullLogger<EntryAdminService>.Instance);
    }

    /// <summary>The overview service acting as the given user. Null means nobody is signed in.</summary>
    public OverviewService CreateOverviewService(string? actingUserId)
    {
        var user = actingUserId is null ? null : new CurrentUser(actingUserId, "Test", IsAdmin: false);
        var guard = new AdminGuard(new FakeCurrentUser(user));
        return new OverviewService(DbFactory, guard, new SettingsService(DbFactory, guard, _settingsCache, Notifier), Time);
    }

    /// <summary>Creates an activity directly in the database. Returns its id.</summary>
    public async Task<int> CreateActivityAsync(string name = "Vysávání", int storyPoints = 3, bool isActive = true, string? icon = "CleaningServices")
    {
        await using var db = DbFactory.CreateDbContext();
        var activity = new Activity
        {
            Name = name, StoryPoints = storyPoints, IsActive = isActive, Icon = icon, CreatedAtUtc = Time.GetUtcNow().UtcDateTime,
        };
        db.Activities.Add(activity);
        await db.SaveChangesAsync();
        return activity.Id;
    }

    /// <summary>Adds an entry directly in the database, at exact times. Returns its id.</summary>
    public async Task<int> AddEntryAsync(
        string userId, int activityId, int storyPoints, DateTime completedAtUtc,
        DateTime? createdAtUtc = null, bool changedByAdmin = false, string? modifiedByUserId = null)
    {
        await using var db = DbFactory.CreateDbContext();
        var entry = new ActivityCompletion
        {
            UserId = userId,
            ActivityId = activityId,
            StoryPoints = storyPoints,
            CompletedAtUtc = completedAtUtc,
            CreatedAtUtc = createdAtUtc ?? completedAtUtc,
            ModifiedAtUtc = changedByAdmin ? (createdAtUtc ?? completedAtUtc) : null,
            ModifiedByUserId = changedByAdmin ? modifiedByUserId ?? userId : null,
        };
        db.ActivityCompletions.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

    /// <summary>Changes the settings row directly (and forgets what the settings service had cached).</summary>
    public async Task ConfigureAsync(int? weeklyLimit = null, string? timeZoneId = null)
    {
        await using var db = DbFactory.CreateDbContext();
        var settings = await db.AppSettings.SingleAsync();
        settings.WeeklyLimitStoryPoints = weeklyLimit ?? settings.WeeklyLimitStoryPoints;
        settings.TimeZoneId = timeZoneId ?? settings.TimeZoneId;
        await db.SaveChangesAsync();
        _settingsCache.Clear();
    }

    /// <summary>The user admin service acting as the given user (as if that user were signed in).</summary>
    public UserAdminService CreateUserAdminService(string actingUserId, bool cookieSaysAdmin = true) =>
        new(ScopeFactory, new FakeCurrentUser(new CurrentUser(actingUserId, "Test", cookieSaysAdmin)), Time, Notifier);

    public ILogger CreateLogger() => _root.GetRequiredService<ILoggerFactory>().CreateLogger("test");

    /// <summary>Creates a user directly (bypassing the seeder). Fails the test if Identity rejects it.</summary>
    public async Task<ApplicationUser> CreateUserAsync(
        string email = "jana@home.local", string password = "heslo1234", bool isActive = true, string? role = null,
        string displayName = "Jana", DateTime? createdAtUtc = null)
    {
        await using var scope = CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            DisplayName = displayName,
            IsActive = isActive,
            CreatedAtUtc = createdAtUtc ?? Time.GetUtcNow().UtcDateTime,
        };

        var result = await users.CreateAsync(user, password);
        Assert.True(result.Succeeded, string.Join(" ", result.Errors.Select(e => e.Description)));

        if (role is not null)
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole(role));
            }

            Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
        }

        return user;
    }

    public void Dispose()
    {
        _settingsCache.Dispose();
        _root.Dispose();
        _database.Dispose();
    }
}

/// <summary>A clock the tests can set to any moment, forwards or backwards (FakeTimeProvider only moves forward).</summary>
public sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void SetUtcNow(DateTimeOffset value) => _now = value;

    public void Advance(TimeSpan by) => _now += by;
}

public sealed class TestDbContextFactory(SqliteTestDatabase database) : IDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext() => database.CreateContext();
}

/// <summary>A fixed signed-in user (or nobody).</summary>
public sealed class FakeCurrentUser(CurrentUser? user) : ICurrentUserService
{
    public Task<CurrentUser?> GetAsync() => Task.FromResult(user);

    public async Task<CurrentUser> GetRequiredAsync()
        => await GetAsync() ?? throw new UnauthorizedAccessException();
}
