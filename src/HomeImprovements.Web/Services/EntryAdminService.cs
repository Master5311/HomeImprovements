using System.Globalization;
using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

/// <summary>Which entries the admin list shows. The dates are local days, both ends included.</summary>
public sealed record EntryFilter(string? UserId = null, int? ActivityId = null, DateOnly? From = null, DateOnly? To = null);

/// <summary>An entry as the admin list and the edit dialog need it.</summary>
public sealed record AdminEntry(
    int Id,
    string UserId,
    string UserName,
    bool UserActive,
    int ActivityId,
    string ActivityName,
    string? ActivityIcon,
    bool ActivityActive,
    int StoryPoints,
    DateTime CompletedAtUtc,
    DateTime CreatedAtUtc,
    DateTime? ModifiedAtUtc,
    string? ModifiedByName,
    bool IsBackdated,
    Guid Version,
    string? Note = null);

public sealed record EntryPage(IReadOnlyList<AdminEntry> Items, int Total, int Page, int PageSize)
{
    public int PageCount => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
}

public sealed record UserChoice(string Id, string Name, bool IsActive);

public sealed record ActivityChoice(int Id, string Name, int StoryPoints, bool IsActive);

/// <summary>Who and what an entry can be assigned to, and the household's time zone (for showing and entering times).</summary>
public sealed record EntryChoices(IReadOnlyList<UserChoice> Users, IReadOnlyList<ActivityChoice> Activities, string TimeZoneId);

/// <summary>
/// The values of an entry the admin saves. <see cref="CompletedLocal"/> is the wall-clock time in the household's time zone.
/// <see cref="Version"/> is the one the admin saw (required when editing or deleting, null when adding).
/// </summary>
public sealed record SaveEntryRequest(string UserId, int ActivityId, int StoryPoints, DateTime CompletedLocal, Guid? Version = null, string? Note = null);

/// <summary>
/// The admin's view of all entries: find, add, correct and delete. Unlike a member, the admin may set any date in the past,
/// reassign an entry to another member and change its points. Everything is checked against the database (the caller must be
/// an active admin) and every change tells the open overview pages. An edit that started from an older version of the entry
/// is refused instead of overwriting another admin's change.
/// </summary>
public sealed class EntryAdminService(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AdminGuard guard,
    SettingsService settings,
    TimeProvider time,
    OverviewNotifier notifier,
    ILogger<EntryAdminService> logger)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public const string ChangedMeanwhileMessage = "Záznam byl mezitím změněn nebo smazán, načtěte jej znovu.";

    private static readonly StringComparer Czech = StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);

    // ---- reading ----

    /// <summary>One page of entries, the newest (by the time the activity was done) first.</summary>
    public async Task<EntryPage> QueryAsync(EntryFilter? filter = null, int page = 1, int pageSize = DefaultPageSize, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var tz = (await settings.GetAsync(ct)).TimeZoneId;
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        filter ??= new EntryFilter();

        var query = db.ActivityCompletions.AsNoTracking().AsQueryable();

        if (!string.IsNullOrEmpty(filter.UserId))
        {
            query = query.Where(c => c.UserId == filter.UserId);
        }

        if (filter.ActivityId is { } activityId)
        {
            query = query.Where(c => c.ActivityId == activityId);
        }

        if (filter.From is { } from)
        {
            var fromUtc = WeekCalculator.LocalToUtc(from.ToDateTime(TimeOnly.MinValue), tz);
            query = query.Where(c => c.CompletedAtUtc >= fromUtc);
        }

        if (filter.To is { } to)
        {
            var toUtc = WeekCalculator.LocalToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), tz);
            query = query.Where(c => c.CompletedAtUtc < toUtc);
        }

        var total = await query.CountAsync(ct);
        var pageCount = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        page = Math.Clamp(page, 1, pageCount);

        var rows = await Project(query
                .OrderByDescending(c => c.CompletedAtUtc)
                .ThenByDescending(c => c.Id)
                .Skip((page - 1) * pageSize)
                .Take(pageSize))
            .ToListAsync(ct);

        return new EntryPage([.. rows.Select(r => Map(r, tz))], total, page, pageSize);
    }

    /// <summary>The members and activities an entry can be assigned to (inactive ones included, marked as such).</summary>
    public async Task<EntryChoices> GetChoicesAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var users = await db.Users.AsNoTracking()
            .Select(u => new UserChoice(u.Id, u.DisplayName, u.IsActive))
            .ToListAsync(ct);

        // A one-off task is only an option once it has been completed (so an existing entry of it can be edited).
        var activities = await db.Activities.AsNoTracking()
            .Where(a => a.AssignedUserId == null || a.Completions.Any())
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Id)
            .Select(a => new ActivityChoice(a.Id, a.Name, a.StoryPoints, a.IsActive))
            .ToListAsync(ct);

        return new EntryChoices([.. users.OrderBy(u => u.Name, Czech)], activities, (await settings.GetAsync(ct)).TimeZoneId);
    }

    // ---- changing ----

    /// <summary>Adds an entry for a member, e.g. one that a child forgot to record. It counts as changed by the admin.</summary>
    public async Task<AdminEntry> AddAsync(SaveEntryRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var adminId = await guard.RequireAdminAsync(db, ct);
        var tz = (await settings.GetAsync(ct)).TimeZoneId;
        var now = time.GetUtcNow().UtcDateTime;

        var completedUtc = await ValidateAsync(db, request, currentOwnerId: null, now, tz, ct);

        var entry = new ActivityCompletion
        {
            UserId = request.UserId,
            ActivityId = request.ActivityId,
            StoryPoints = request.StoryPoints,
            CompletedAtUtc = completedUtc,
            CreatedAtUtc = now,
            ModifiedAtUtc = now,
            ModifiedByUserId = adminId,
            Note = NormalizeNote(request.Note),
        };
        db.ActivityCompletions.Add(entry);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Admin {AdminId} added entry {EntryId} for user {UserId} (activity {ActivityId}, {Points} SP, for {CompletedAtUtc:u}).",
            adminId, entry.Id, entry.UserId, entry.ActivityId, entry.StoryPoints, completedUtc);
        notifier.NotifyChanged();

        return await LoadAsync(db, entry.Id, tz, ct);
    }

    /// <summary>Changes the member, the activity, the points and the time of an entry.</summary>
    public async Task<AdminEntry> UpdateAsync(int id, SaveEntryRequest request, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var adminId = await guard.RequireAdminAsync(db, ct);
        var tz = (await settings.GetAsync(ct)).TimeZoneId;
        var now = time.GetUtcNow().UtcDateTime;

        var entry = await FindForChangeAsync(db, id, request.Version, ct);
        var completedUtc = await ValidateAsync(db, request, currentOwnerId: entry.UserId, now, tz, ct);

        entry.UserId = request.UserId;
        entry.ActivityId = request.ActivityId;
        entry.StoryPoints = request.StoryPoints;
        entry.CompletedAtUtc = completedUtc;
        entry.ModifiedAtUtc = now;
        entry.ModifiedByUserId = adminId;
        entry.Note = NormalizeNote(request.Note);

        await SaveAsync(db, ct);

        logger.LogInformation(
            "Admin {AdminId} changed entry {EntryId} (user {UserId}, activity {ActivityId}, {Points} SP, for {CompletedAtUtc:u}).",
            adminId, id, entry.UserId, entry.ActivityId, entry.StoryPoints, completedUtc);
        notifier.NotifyChanged();

        return await LoadAsync(db, id, tz, ct);
    }

    /// <summary>Deletes an entry for good.</summary>
    public async Task DeleteAsync(int id, Guid version, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var adminId = await guard.RequireAdminAsync(db, ct);

        var entry = await FindForChangeAsync(db, id, version, ct);
        var (userId, activityId, points, completedUtc) = (entry.UserId, entry.ActivityId, entry.StoryPoints, entry.CompletedAtUtc);

        db.ActivityCompletions.Remove(entry);

        // Deleting the entry of a one-off task opens the task again.
        var task = await db.Activities.FirstOrDefaultAsync(a => a.Id == activityId && a.AssignedUserId != null, ct);
        if (task is not null)
        {
            task.IsActive = true;
            task.CompletionSeenAtUtc = null; // a later completion is announced to the author again
        }

        await SaveAsync(db, ct);

        logger.LogInformation(
            "Admin {AdminId} deleted entry {EntryId} (user {UserId}, activity {ActivityId}, {Points} SP, for {CompletedAtUtc:u}).",
            adminId, id, userId, activityId, points, completedUtc);
        notifier.NotifyChanged();
    }

    // ---- helpers ----

    /// <summary>Loads an entry for editing or deleting and arranges that a changed version is noticed.</summary>
    private static async Task<ActivityCompletion> FindForChangeAsync(ApplicationDbContext db, int id, Guid? version, CancellationToken ct)
    {
        var entry = await db.ActivityCompletions.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new DomainException(ChangedMeanwhileMessage); // deleted meanwhile

        if (version is not { } seen)
        {
            throw new ArgumentException("The version the admin saw is required.", nameof(version));
        }

        if (entry.Version != seen)
        {
            throw new DomainException(ChangedMeanwhileMessage);
        }

        // Also compared by the database when saving, in case somebody saves between this check and then.
        db.Entry(entry).Property(c => c.Version).OriginalValue = seen;
        return entry;
    }

    private static async Task SaveAsync(ApplicationDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new DomainException(ChangedMeanwhileMessage);
        }
    }

    /// <summary>Trims the note; blank means no note. Too long is refused.</summary>
    private static string? NormalizeNote(string? note)
    {
        note = note?.Trim();
        if (string.IsNullOrEmpty(note))
        {
            return null;
        }

        if (note.Length > ActivityCompletion.NoteMaxLength)
        {
            throw new DomainException($"Poznámka může mít nejvýše {ActivityCompletion.NoteMaxLength} znaků.");
        }

        return note;
    }

    /// <summary>Checks the values and returns the time of the entry in UTC.</summary>
    private static async Task<DateTime> ValidateAsync(
        ApplicationDbContext db, SaveEntryRequest request, string? currentOwnerId, DateTime nowUtc, string timeZoneId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == request.UserId, ct)
            ?? throw new DomainException("Uživatel nebyl nalezen.");

        // A deactivated member keeps their old entries, but nothing new is assigned to them.
        if (!user.IsActive && user.Id != currentOwnerId)
        {
            throw new DomainException($"Záznam nelze přiřadit deaktivovanému uživateli {user.DisplayName}.");
        }

        if (!await db.Activities.AnyAsync(a => a.Id == request.ActivityId, ct))
        {
            throw new DomainException("Činnost nebyla nalezena.");
        }

        if (request.StoryPoints is < Activity.MinStoryPoints or > Activity.MaxStoryPoints)
        {
            throw new DomainException($"Body musí být celé číslo od {Activity.MinStoryPoints} do {Activity.MaxStoryPoints}.");
        }

        var completedUtc = WeekCalculator.LocalToUtc(request.CompletedLocal, timeZoneId);
        if (completedUtc > nowUtc.AddMinutes(1))
        {
            throw new DomainException("Čas zápisu nemůže být v budoucnosti.");
        }

        if (completedUtc.Year < 2000)
        {
            throw new DomainException("Datum je příliš vzdálené.");
        }

        return completedUtc;
    }

    private static async Task<AdminEntry> LoadAsync(ApplicationDbContext db, int id, string timeZoneId, CancellationToken ct)
    {
        var row = await Project(db.ActivityCompletions.AsNoTracking().Where(c => c.Id == id)).SingleAsync(ct);
        return Map(row, timeZoneId);
    }

    private sealed class Row
    {
        public int Id { get; init; }
        public string UserId { get; init; } = string.Empty;
        public string UserName { get; init; } = string.Empty;
        public bool UserActive { get; init; }
        public int ActivityId { get; init; }
        public string ActivityName { get; init; } = string.Empty;
        public string? ActivityIcon { get; init; }
        public bool ActivityActive { get; init; }
        public int StoryPoints { get; init; }
        public DateTime CompletedAtUtc { get; init; }
        public DateTime CreatedAtUtc { get; init; }
        public DateTime? ModifiedAtUtc { get; init; }
        public string? ModifiedByName { get; init; }
        public Guid Version { get; init; }
        public string? Note { get; init; }
    }

    private static IQueryable<Row> Project(IQueryable<ActivityCompletion> query) =>
        query.Select(c => new Row
        {
            Id = c.Id,
            UserId = c.UserId,
            UserName = c.User.DisplayName,
            UserActive = c.User.IsActive,
            ActivityId = c.ActivityId,
            ActivityName = c.Activity.Name,
            ActivityIcon = c.Activity.Icon,
            ActivityActive = c.Activity.IsActive,
            StoryPoints = c.StoryPoints,
            CompletedAtUtc = c.CompletedAtUtc,
            CreatedAtUtc = c.CreatedAtUtc,
            ModifiedAtUtc = c.ModifiedAtUtc,
            ModifiedByName = c.ModifiedByUser == null ? null : c.ModifiedByUser.DisplayName,
            Version = c.Version,
            Note = c.Note,
        });

    private static AdminEntry Map(Row r, string timeZoneId)
    {
        DateOnly LocalDay(DateTime utc) => WeekCalculator.LocalDate(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZoneId);

        return new AdminEntry(
            r.Id, r.UserId, r.UserName, r.UserActive, r.ActivityId, r.ActivityName, r.ActivityIcon, r.ActivityActive,
            r.StoryPoints, r.CompletedAtUtc, r.CreatedAtUtc, r.ModifiedAtUtc, r.ModifiedByName,
            IsBackdated: LocalDay(r.CompletedAtUtc) != LocalDay(r.CreatedAtUtc),
            r.Version,
            r.Note);
    }
}
