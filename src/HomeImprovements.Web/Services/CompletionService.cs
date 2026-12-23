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
    DateTime CompletedAtUtc,
    bool CanUndo);

/// <summary>What to show on the history page. Everything is optional: no filter means all entries.</summary>
public sealed record HistoryFilter(IReadOnlyCollection<int>? ActivityIds = null, DateOnly? From = null, DateOnly? To = null)
{
    public bool IsEmpty => (ActivityIds is null || ActivityIds.Count == 0) && From is null && To is null;
}

public sealed record HistoryEntry(
    int Id,
    string ActivityName,
    string? Icon,
    int StoryPoints,
    DateTime CompletedAtUtc,
    bool CanUndo,
    bool ChangedByAdmin,
    string? Note = null);

/// <summary>One week of the history. <see cref="WeekPoints"/> is the whole week (as in the overview), <see cref="ShownPoints"/> only the entries that pass the filter.</summary>
public sealed record HistoryWeek(WeekRange Week, int WeekPoints, int ShownPoints, IReadOnlyList<HistoryEntry> Entries);

/// <summary>A page of the history: some weeks, newest first. Pass <see cref="NextBeforeUtc"/> to get the next (older) page.</summary>
public sealed record HistoryPage(
    IReadOnlyList<HistoryWeek> Weeks,
    int WeeklyLimit,
    bool HasMore,
    DateTime? NextBeforeUtc,
    string TimeZoneId);

public sealed record ActivityChoiceForHistory(int Id, string Name);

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
    OverviewNotifier notifier,
    ILogger<CompletionService> logger)
{
    /// <summary>The same entry saved again within this many seconds is taken for an accidental double submit.</summary>
    public const int DoubleSubmitSeconds = 10;

    public const string OutsideWeekMessage = "Činnost lze zaznamenat jen pro dny aktuálního týdne.";

    public const string NotUndoableTodayMessage = "Záznam lze zrušit jen v den, kdy byl zapsán.";

    public const string NotUndoableAdminMessage = "Záznam upravil správce, proto ho už nelze zrušit.";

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

        // Tracked: a one-off task is switched off below, in the same save as the entry.
        var activity = await db.Activities.FirstOrDefaultAsync(a => a.Id == activityId, ct)
            ?? throw new DomainException("Činnost nebyla nalezena.");
        if (activity.AssignedUserId is not null && activity.AssignedUserId != userId)
        {
            throw new DomainException("Činnost nebyla nalezena."); // somebody else's one-off task
        }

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
        if (activity.IsOneOff)
        {
            activity.IsActive = false; // done: gone from the list, the entry stays in the history
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException("Úkol byl mezitím změněn nebo smazán. Načtěte stránku znovu.");
        }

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
        var app = await settings.GetAsync(ct);
        var now = time.GetUtcNow();

        var rows = await db.ActivityCompletions
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAtUtc)
            .ThenByDescending(c => c.Id)
            .Take(Math.Clamp(count, 1, 50))
            .Select(c => new
            {
                c.Id,
                c.Activity.Name,
                c.Activity.Icon,
                c.StoryPoints,
                c.CompletedAtUtc,
                c.CreatedAtUtc,
                ChangedByAdmin = c.ModifiedAtUtc != null,
            })
            .ToListAsync(ct);

        return [.. rows.Select(r => new RecentCompletion(
            r.Id, r.Name, r.Icon, r.StoryPoints, r.CompletedAtUtc, CanUndo(r.CreatedAtUtc, r.ChangedByAdmin, now, app.TimeZoneId)))];
    }

    /// <summary>
    /// Takes back one of the signed-in user's own entries. Allowed on the day it was <i>recorded</i> (in the household's
    /// time zone), whichever day it is for, so an entry backdated to Monday can still be undone today. An entry an admin
    /// has changed can't be undone by its owner. Anything that isn't the user's own is reported as not found.
    /// </summary>
    public async Task UndoAsync(int completionId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        var entry = await db.ActivityCompletions
            .Include(c => c.Activity)
            .FirstOrDefaultAsync(c => c.Id == completionId && c.UserId == userId, ct)
            ?? throw new DomainException("Záznam nebyl nalezen.");

        var app = await settings.GetAsync(ct);
        var now = time.GetUtcNow();

        if (entry.ModifiedAtUtc is not null)
        {
            throw new DomainException(NotUndoableAdminMessage);
        }

        if (!CanUndo(entry.CreatedAtUtc, changedByAdmin: false, now, app.TimeZoneId))
        {
            throw new DomainException(NotUndoableTodayMessage);
        }

        db.ActivityCompletions.Remove(entry);
        if (entry.Activity.IsOneOff)
        {
            entry.Activity.IsActive = true; // the task is open again
            entry.Activity.CompletionSeenAtUtc = null; // a later completion is announced to the author again
        }

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "User {UserId} undid entry {EntryId} ({Activity}, {Points} SP, for {CompletedAtUtc:u}).",
            userId, completionId, entry.Activity.Name, entry.StoryPoints, entry.CompletedAtUtc);
        notifier.NotifyChanged();
    }

    /// <summary>The undo rule: the entry was recorded today (local date) and no admin has touched it.</summary>
    public static bool CanUndo(DateTime createdAtUtc, bool changedByAdmin, DateTimeOffset now, string timeZoneId) =>
        !changedByAdmin
        && WeekCalculator.LocalDate(new DateTimeOffset(DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc)), timeZoneId)
           == WeekCalculator.LocalDate(now, timeZoneId);

    /// <summary>
    /// The signed-in user's own entries grouped by week, newest week first. Only weeks that have matching entries appear.
    /// Pass the previous page's <see cref="HistoryPage.NextBeforeUtc"/> as <paramref name="beforeUtc"/> to continue further back.
    /// </summary>
    public async Task<HistoryPage> GetMyHistoryAsync(
        HistoryFilter? filter = null, DateTime? beforeUtc = null, int weeks = 4, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);
        var app = await settings.GetAsync(ct);
        var tz = app.TimeZoneId;
        var now = time.GetUtcNow();
        weeks = Math.Clamp(weeks, 1, 26);
        filter ??= new HistoryFilter();

        var query = db.ActivityCompletions.AsNoTracking().Where(c => c.UserId == userId);

        if (filter.ActivityIds is { Count: > 0 } activityIds)
        {
            query = query.Where(c => activityIds.Contains(c.ActivityId));
        }

        if (filter.From is { } from)
        {
            var fromUtc = WeekCalculator.LocalToUtc(from.ToDateTime(TimeOnly.MinValue), tz);
            query = query.Where(c => c.CompletedAtUtc >= fromUtc);
        }

        if (filter.To is { } to)
        {
            var toUtc = WeekCalculator.LocalToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), tz); // the whole last day
            query = query.Where(c => c.CompletedAtUtc < toUtc);
        }

        if (beforeUtc is { } before)
        {
            query = query.Where(c => c.CompletedAtUtc < before);
        }

        var rows = await query
            .OrderByDescending(c => c.CompletedAtUtc)
            .ThenByDescending(c => c.Id)
            .Select(c => new
            {
                c.Id,
                c.Activity.Name,
                c.Activity.Icon,
                c.StoryPoints,
                c.CompletedAtUtc,
                c.CreatedAtUtc,
                ChangedByAdmin = c.ModifiedAtUtc != null,
                c.Note,
            })
            .ToListAsync(ct);

        // Group by the week of each entry, in the household's time zone.
        var weekCache = new Dictionary<DateOnly, WeekRange>();
        WeekRange WeekOf(DateTime utc)
        {
            var day = WeekCalculator.LocalDate(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), tz);
            var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
            if (!weekCache.TryGetValue(monday, out var week))
            {
                week = WeekCalculator.GetWeekOf(monday, tz);
                weekCache[monday] = week;
            }

            return week;
        }

        var grouped = rows
            .GroupBy(r => WeekOf(r.CompletedAtUtc).StartDate)
            .OrderByDescending(g => g.Key)
            .ToList();

        var taken = grouped.Take(weeks).ToList();
        var hasMore = grouped.Count > taken.Count;

        // The whole week's points (not only what passes the filter), for the comparison with the limit.
        var totals = new Dictionary<DateOnly, int>();
        if (taken.Count > 0)
        {
            var oldest = WeekCalculator.GetWeekOf(taken[^1].Key, tz);
            var newest = WeekCalculator.GetWeekOf(taken[0].Key, tz);
            var all = await db.ActivityCompletions
                .AsNoTracking()
                .Where(c => c.UserId == userId && c.CompletedAtUtc >= oldest.StartUtc && c.CompletedAtUtc < newest.EndUtc)
                .Select(c => new { c.StoryPoints, c.CompletedAtUtc })
                .ToListAsync(ct);

            foreach (var group in all.GroupBy(c => WeekOf(c.CompletedAtUtc).StartDate))
            {
                totals[group.Key] = group.Sum(c => c.StoryPoints);
            }
        }

        var result = taken
            .Select(g =>
            {
                var entries = g
                    .Select(r => new HistoryEntry(
                        r.Id, r.Name, r.Icon, r.StoryPoints, r.CompletedAtUtc,
                        CanUndo(r.CreatedAtUtc, r.ChangedByAdmin, now, tz), r.ChangedByAdmin, r.Note))
                    .ToList();

                return new HistoryWeek(weekCache[g.Key], totals.GetValueOrDefault(g.Key), entries.Sum(e => e.StoryPoints), entries);
            })
            .ToList();

        return new HistoryPage(result, app.WeeklyLimitStoryPoints, hasMore, hasMore ? result[^1].Week.StartUtc : null, tz);
    }

    /// <summary>The activities the signed-in user has entries for, for the filter on the history page.</summary>
    public async Task<IReadOnlyList<ActivityChoiceForHistory>> GetMyActivityChoicesAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        var rows = await db.ActivityCompletions
            .AsNoTracking()
            .Where(c => c.UserId == userId)
            .Select(c => new ActivityChoiceForHistory(c.ActivityId, c.Activity.Name))
            .Distinct()
            .ToListAsync(ct);

        var czech = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);
        return [.. rows.OrderBy(r => r.Name, czech)];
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
