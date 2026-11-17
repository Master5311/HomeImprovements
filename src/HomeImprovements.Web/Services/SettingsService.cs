using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace HomeImprovements.Web.Services;

/// <summary>The application-wide settings as the rest of the code needs them.</summary>
public sealed record AppSettingsInfo(int WeeklyLimitStoryPoints, string TimeZoneId);

/// <summary>
/// Application-wide settings (a single row). Reading is for server code (the overview, the week calculation)
/// and is cached. Changing the weekly limit is for admins only and drops the cache.
/// The current limit applies to every week, past ones included.
/// </summary>
public sealed class SettingsService(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AdminGuard guard,
    IMemoryCache cache,
    OverviewNotifier notifier)
{
    private const string CacheKey = "app-settings";

    /// <summary>Safety net: even if a change were made behind the app's back, it shows up within this time.</summary>
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);

    public async Task<AppSettingsInfo> GetAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out AppSettingsInfo? cached) && cached is not null)
        {
            return cached;
        }

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var settings = await LoadOrCreateAsync(db, ct);

        var info = ToInfo(settings);
        cache.Set(CacheKey, info, CacheLifetime);
        return info;
    }

    /// <summary>Sets the weekly story point limit for everybody. Returns the saved settings.</summary>
    public async Task<AppSettingsInfo> UpdateWeeklyLimitAsync(int weeklyLimit, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        if (weeklyLimit is < AppSettings.MinWeeklyLimit or > AppSettings.MaxWeeklyLimit)
        {
            throw new DomainException(
                $"Týdenní limit musí být celé číslo od {AppSettings.MinWeeklyLimit} do {AppSettings.MaxWeeklyLimit}.");
        }

        var settings = await LoadOrCreateAsync(db, ct);
        settings.WeeklyLimitStoryPoints = weeklyLimit;
        await db.SaveChangesAsync(ct);

        cache.Remove(CacheKey);
        notifier.NotifyChanged(); // the overview shows the limit
        return ToInfo(settings);
    }

    /// <summary>The migration creates the row. If somebody deleted it, it is created again with the defaults.</summary>
    private static async Task<AppSettings> LoadOrCreateAsync(ApplicationDbContext db, CancellationToken ct)
    {
        var settings = await db.AppSettings.FirstOrDefaultAsync(s => s.Id == AppSettings.SingletonId, ct);
        if (settings is not null)
        {
            return settings;
        }

        settings = new AppSettings();
        db.AppSettings.Add(settings);
        await db.SaveChangesAsync(ct);
        return settings;
    }

    private static AppSettingsInfo ToInfo(AppSettings settings) => new(settings.WeeklyLimitStoryPoints, settings.TimeZoneId);
}
