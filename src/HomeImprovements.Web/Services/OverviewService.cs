using System.Globalization;
using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

public enum ProgressStatus
{
    /// <summary>No points this week.</summary>
    NotStarted,

    /// <summary>Some points, less than 75 % of the limit.</summary>
    InProgress,

    /// <summary>75 % of the limit or more, but not there yet.</summary>
    AlmostDone,

    /// <summary>The limit is reached (or exceeded).</summary>
    Done,
}

/// <summary>What a member did in one activity during the week.</summary>
public sealed record ActivityShare(string ActivityName, string? Icon, int Count, int Points);

/// <summary>One member's week compared with the weekly limit.</summary>
public sealed record MemberProgress(
    string UserId,
    string DisplayName,
    bool IsActive,
    int Points,
    int Percent,
    int Remaining,
    ProgressStatus Status,
    int CompletionCount,
    IReadOnlyList<ActivityShare> Activities);

public sealed record WeeklyOverview(
    WeekRange Week,
    int Limit,
    IReadOnlyList<MemberProgress> Members,
    int FamilyTotal,
    int MembersDone);

/// <summary>The weekly overview: every member's points in a week against the weekly limit.</summary>
public sealed class OverviewService(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AdminGuard guard,
    SettingsService settings,
    TimeProvider time)
{
    private static readonly StringComparer CzechNames = StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);

    /// <summary>Share of the limit that makes a member "almost done", as a fraction: 3/4.</summary>
    private const int AlmostDoneNumerator = 3;
    private const int AlmostDoneDenominator = 4;

    /// <summary>
    /// The overview of a week, for any signed-in user.
    /// Who is listed: in the current week every active member. In a finished week the active members who existed
    /// by then (or have entries) plus deactivated members who have entries. A deactivated member never shows in the current week.
    /// </summary>
    public async Task<WeeklyOverview> GetWeeklyOverviewAsync(WeekRange week, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireActiveUserAsync(db, ct);

        var limit = (await settings.GetAsync(ct)).WeeklyLimitStoryPoints;
        var weekFinished = week.EndUtc <= time.GetUtcNow().UtcDateTime;

        var users = await db.Users
            .AsNoTracking()
            .Select(u => new { u.Id, u.DisplayName, u.IsActive, u.CreatedAtUtc })
            .ToListAsync(ct);

        // One grouped query for the whole week: per member and activity, how many entries and how many points.
        var rows = await db.ActivityCompletions
            .AsNoTracking()
            .Where(c => c.CompletedAtUtc >= week.StartUtc && c.CompletedAtUtc < week.EndUtc)
            .GroupBy(c => new { c.UserId, c.ActivityId, c.Activity.Name, c.Activity.Icon })
            .Select(g => new
            {
                g.Key.UserId,
                g.Key.Name,
                g.Key.Icon,
                Count = g.Count(),
                Points = g.Sum(c => c.StoryPoints),
            })
            .ToListAsync(ct);

        var rowsByUser = rows.ToLookup(r => r.UserId);
        var members = new List<MemberProgress>();

        foreach (var user in users)
        {
            var mine = rowsByUser[user.Id].ToList();
            var hasEntries = mine.Count > 0;

            var listed = user.IsActive
                ? !weekFinished || user.CreatedAtUtc < week.EndUtc || hasEntries
                : weekFinished && hasEntries;
            if (!listed)
            {
                continue;
            }

            var points = mine.Sum(r => r.Points);
            members.Add(new MemberProgress(
                user.Id,
                user.DisplayName,
                user.IsActive,
                points,
                PercentOf(points, limit),
                Math.Max(0, limit - points),
                StatusOf(points, limit),
                mine.Sum(r => r.Count),
                [.. mine
                    .OrderByDescending(r => r.Points)
                    .ThenBy(r => r.Name, CzechNames)
                    .Select(r => new ActivityShare(r.Name, r.Icon, r.Count, r.Points))]));
        }

        var ordered = members
            .OrderByDescending(m => m.Points)
            .ThenBy(m => m.DisplayName, CzechNames)
            .ThenBy(m => m.UserId, StringComparer.Ordinal)
            .ToList();

        return new WeeklyOverview(
            week,
            limit,
            ordered,
            ordered.Sum(m => m.Points),
            ordered.Count(m => m.Status == ProgressStatus.Done));
    }

    /// <summary>Whole percent of the limit, rounded down, so it never says 100 % before the limit is reached. May exceed 100.</summary>
    public static int PercentOf(int points, int limit) => limit > 0 ? (int)(points * 100L / limit) : 0;

    public static ProgressStatus StatusOf(int points, int limit)
    {
        if (points <= 0)
        {
            return ProgressStatus.NotStarted;
        }

        if (points >= limit)
        {
            return ProgressStatus.Done;
        }

        // Exact integer arithmetic: points / limit >= 3 / 4.
        return points * AlmostDoneDenominator >= limit * AlmostDoneNumerator ? ProgressStatus.AlmostDone : ProgressStatus.InProgress;
    }
}
