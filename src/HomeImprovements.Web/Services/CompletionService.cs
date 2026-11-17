using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

/// <summary>What the record page needs: today, the days that may be chosen, and the user's progress this week.</summary>
public sealed record RecordingContext(
    DateOnly Today,
    IReadOnlyList<DateOnly> Days,
    int WeekPoints,
    int WeeklyLimit,
    string TimeZoneId);

/// <summary>An entry that was just saved.</summary>
public sealed record RecordedCompletion(
    int Id,
    string ActivityName,
    int StoryPoints,
    DateOnly Day,
    DateTime CompletedAtUtc);

/// <summary>The outcome of recording: the entry, the new weekly total and whether this entry reached the limit.</summary>
public sealed record RecordResult(
    RecordedCompletion Completion,
    int WeekPoints,
    int WeeklyLimit,
    bool LimitReachedNow);

/// <summary>A recent entry of the signed-in user, for the "naposledy zaznamenáno" list.</summary>
public sealed record RecentCompletion(
    int Id,
    string ActivityName,
    string? Icon,
    int StoryPoints,
    DateTime CompletedAtUtc);

/// <summary>
/// Recording that a member finished an activity. The member is always the signed-in user, never a parameter.
/// An entry may be for today or for an earlier day of the current week (Monday to today, in the household's
/// time zone) and keeps its own copy of the activity's story points.
/// </summary>
public sealed class CompletionService(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AdminGuard guard,
    SettingsService settings,
    TimeProvider time,
    OverviewNotifier notifier)
{
    /// <summary>The same entry saved again within this many seconds is taken for an accidental double submit.</summary>
    public const int DoubleSubmitSeconds = 10;

    public const string OutsideWeekMessage = "Činnost lze zaznamenat jen pro dny aktuálního týdne.";

    public async Task<RecordingContext> GetRecordingContextAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);
        var app = await settings.GetAsync(ct);

        var now = time.GetUtcNow();
        var week = WeekCalculator.GetWeek(now, app.TimeZoneId);
        var today = WeekCalculator.LocalDate(now, app.TimeZoneId);

        return new RecordingContext(
            today,
            [.. week.Days.Where(d => d <= today)],
            await WeekPointsAsync(db, userId, week, ct),
            app.WeeklyLimitStoryPoints,
            app.TimeZoneId);
    }

    /// <summary>
    /// Records an activity as finished by the signed-in user. <paramref name="day"/> is a local date:
    /// null means today, an earlier day of this week is allowed, anything else is refused.
    /// </summary>
    public async Task<RecordResult> RecordAsync(int activityId, DateOnly? day = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        var activity = await db.Activities.AsNoTracking().FirstOrDefaultAsync(a => a.Id == activityId, ct)
            ?? throw new DomainException("Činnost nebyla nalezena.");
        if (!activity.IsActive)
        {
            throw new DomainException($"Činnost „{activity.Name}“ už není aktivní a nelze ji zaznamenat.");
        }

        var app = await settings.GetAsync(ct);
        var now = time.GetUtcNow();
        var week = WeekCalculator.GetWeek(now, app.TimeZoneId);
        var today = WeekCalculator.LocalDate(now, app.TimeZoneId);

        var chosenDay = day ?? today;
        if (chosenDay > today || !week.Contains(chosenDay))
        {
            throw new DomainException(OutsideWeekMessage);
        }

        var completedAtUtc = CompletedAtUtc(now, chosenDay, today, app.TimeZoneId);
        await EnsureNotDoubleSubmittedAsync(db, userId, activityId, chosenDay, now.UtcDateTime, app.TimeZoneId, ct);

        var pointsBefore = await WeekPointsAsync(db, userId, week, ct);

        var completion = new ActivityCompletion
        {
            UserId = userId,
            ActivityId = activityId,
            StoryPoints = activity.StoryPoints, // a copy: later changes to the activity don't rewrite history
            CompletedAtUtc = completedAtUtc,
            CreatedAtUtc = now.UtcDateTime,
        };
        db.ActivityCompletions.Add(completion);
        await db.SaveChangesAsync(ct);
        notifier.NotifyChanged(); // open overview pages update by themselves

        var pointsAfter = pointsBefore + activity.StoryPoints;
        return new RecordResult(
            new RecordedCompletion(completion.Id, activity.Name, activity.StoryPoints, chosenDay, completedAtUtc),
            pointsAfter,
            app.WeeklyLimitStoryPoints,
            LimitReachedNow: pointsBefore < app.WeeklyLimitStoryPoints && pointsAfter >= app.WeeklyLimitStoryPoints);
    }

    /// <summary>The signed-in user's latest entries, the most recently recorded first.</summary>
    public async Task<IReadOnlyList<RecentCompletion>> GetMyRecentAsync(int count = 5, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        return await db.ActivityCompletions
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAtUtc)
            .ThenByDescending(c => c.Id)
            .Take(Math.Clamp(count, 1, 50))
            .Select(c => new RecentCompletion(c.Id, c.Activity.Name, c.Activity.Icon, c.StoryPoints, c.CompletedAtUtc))
            .ToListAsync(ct);
    }

    // ---- helpers ----

    /// <summary>
    /// Today: right now. An earlier day: that day at the current time of day, so the entry always falls inside the
    /// chosen day (a time that doesn't exist on a clock-change day moves forward, see <see cref="WeekCalculator.LocalToUtc(DateTime,string)"/>).
    /// </summary>
    private static DateTime CompletedAtUtc(DateTimeOffset now, DateOnly chosenDay, DateOnly today, string timeZoneId)
    {
        if (chosenDay == today)
        {
            return now.UtcDateTime;
        }

        var timeOfDay = TimeOnly.FromDateTime(WeekCalculator.LocalDateTime(now, timeZoneId));
        return WeekCalculator.LocalToUtc(chosenDay.ToDateTime(timeOfDay), timeZoneId);
    }

    /// <summary>
    /// Refuses the same entry (same activity, same day) saved a moment ago, e.g. by a double tap.
    /// Logging one activity for several different days in a row is fine.
    /// </summary>
    private static async Task EnsureNotDoubleSubmittedAsync(
        ApplicationDbContext db, string userId, int activityId, DateOnly day, DateTime nowUtc, string timeZoneId, CancellationToken ct)
    {
        var recentSince = nowUtc.AddSeconds(-DoubleSubmitSeconds);
        var dayStartUtc = WeekCalculator.LocalToUtc(day.ToDateTime(TimeOnly.MinValue), timeZoneId);
        var dayEndUtc = WeekCalculator.LocalToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue), timeZoneId);

        var duplicate = await db.ActivityCompletions.AnyAsync(c =>
            c.UserId == userId
            && c.ActivityId == activityId
            && c.CreatedAtUtc >= recentSince
            && c.CompletedAtUtc >= dayStartUtc
            && c.CompletedAtUtc < dayEndUtc, ct);

        if (duplicate)
        {
            throw new DomainException("Tento záznam byl právě uložen. Počkejte chvíli, než ho zadáte znovu.");
        }
    }

    private static async Task<int> WeekPointsAsync(ApplicationDbContext db, string userId, WeekRange week, CancellationToken ct) =>
        await db.ActivityCompletions
            .Where(c => c.UserId == userId && c.CompletedAtUtc >= week.StartUtc && c.CompletedAtUtc < week.EndUtc)
            .SumAsync(c => (int?)c.StoryPoints, ct) ?? 0;
}
