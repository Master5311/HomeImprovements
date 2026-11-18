using System.Globalization;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Ui;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

/// <summary>An activity as the admin list shows it.</summary>
public sealed record ActivityListItem(
    int Id,
    string Name,
    string? Description,
    int StoryPoints,
    string? Icon,
    bool IsActive,
    int SortOrder,
    int CompletionCount,
    Guid Version);

/// <summary>An activity as the record-activity dropdown needs it.</summary>
public sealed record ActivityOption(int Id, string Name, int StoryPoints, string? Icon, bool IsOneOff = false, string? Description = null, string? SetBy = null);

/// <summary>The editable fields of an activity. A null <see cref="SortOrder"/> means "last" when creating and "unchanged" when editing.</summary>
public sealed record ActivityInput(
    string Name,
    string? Description,
    int StoryPoints,
    string? Icon,
    int? SortOrder,
    bool IsActive = true);

/// <summary>
/// The list of household activities. Reading the active ones is open to every signed-in user (the dropdown),
/// everything else is for admins. Existing entries keep their own copy of the story points, so editing an
/// activity never changes what has already been logged.
/// </summary>
public sealed class ActivityService(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AdminGuard guard,
    TimeProvider time)
{
    public const int MaxSortOrder = 100_000;

    /// <summary>Gap left between sort orders, so an activity can be put between two others by hand.</summary>
    private const int SortOrderStep = 10;

    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");
    private static readonly StringComparer CzechNames = StringComparer.Create(Czech, ignoreCase: true);

    // ---- reading ----

    /// <summary>All activities for the admin, in list order (sort order, then name).</summary>
    public async Task<IReadOnlyList<ActivityListItem>> GetAllAsync(bool includeInactive = true, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var rows = await db.Activities
            .AsNoTracking()
            .Where(a => a.AssignedUserId == null)
            .Where(a => includeInactive || a.IsActive)
            .Select(a => new ActivityListItem(
                a.Id, a.Name, a.Description, a.StoryPoints, a.Icon, a.IsActive, a.SortOrder, a.Completions.Count(), a.Version))
            .ToListAsync(ct);

        return Ordered(rows, r => r.SortOrder, r => r.Name, r => r.Id);
    }

    /// <summary>
    /// The active activities for the dropdown, for any signed-in user. The user's own one-off tasks come first
    /// (the oldest on top), then the regular activities.
    /// </summary>
    public async Task<IReadOnlyList<ActivityOption>> GetActiveForSelectionAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        var rows = await db.Activities
            .AsNoTracking()
            .Where(a => a.IsActive && a.AssignedUserId == null)
            .Select(a => new { a.Id, a.Name, a.StoryPoints, a.Icon, a.SortOrder })
            .ToListAsync(ct);

        var oneOffs = await db.Activities
            .AsNoTracking()
            .Where(a => a.IsActive && a.AssignedUserId == userId)
            .OrderBy(a => a.CreatedAtUtc).ThenBy(a => a.Id)
            .Select(a => new ActivityOption(a.Id, a.Name, a.StoryPoints, a.Icon, true, a.Description,
                a.CreatedByUser == null ? null : a.CreatedByUser.DisplayName))
            .ToListAsync(ct);

        return [.. oneOffs, .. Ordered(rows, r => r.SortOrder, r => r.Name, r => r.Id)
            .Select(r => new ActivityOption(r.Id, r.Name, r.StoryPoints, r.Icon))];
    }

    // ---- changing ----

    public async Task<ActivityListItem> CreateAsync(ActivityInput input, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var clean = Validate(input);
        await EnsureNameIsFreeAsync(db, clean.Name, exceptId: null, ct);

        var activity = new Activity
        {
            Name = clean.Name,
            Description = clean.Description,
            StoryPoints = clean.StoryPoints,
            Icon = clean.Icon,
            IsActive = clean.IsActive,
            SortOrder = clean.SortOrder ?? await NextSortOrderAsync(db, ct),
            CreatedAtUtc = time.GetUtcNow().UtcDateTime,
        };

        db.Activities.Add(activity);
        await SaveAsync(db, ct);

        return ToItem(activity, completionCount: 0);
    }

    /// <summary>
    /// Changes an activity. When <paramref name="version"/> (the one the admin saw) is given and the activity has been saved
    /// by somebody else since, nothing is overwritten and the admin is asked to load it again.
    /// </summary>
    public async Task<ActivityListItem> UpdateAsync(int id, ActivityInput input, Guid? version = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var activity = await FindAsync(db, id, ct);
        if (version is { } seen)
        {
            if (activity.Version != seen)
            {
                throw ChangedMeanwhile();
            }

            // Also compared by the database when saving, in case somebody saves between this check and then.
            db.Entry(activity).Property(a => a.Version).OriginalValue = seen;
        }

        var clean = Validate(input);
        await EnsureNameIsFreeAsync(db, clean.Name, exceptId: id, ct);

        // Entries keep their own copy of the story points, so none of this touches the history.
        activity.Name = clean.Name;
        activity.Description = clean.Description;
        activity.StoryPoints = clean.StoryPoints;
        activity.Icon = clean.Icon;
        activity.IsActive = clean.IsActive;
        activity.SortOrder = clean.SortOrder ?? activity.SortOrder;
        await SaveAsync(db, ct);

        return ToItem(activity, await db.ActivityCompletions.CountAsync(c => c.ActivityId == id, ct));
    }

    public async Task SetActiveAsync(int id, bool isActive, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var activity = await FindAsync(db, id, ct);
        if (activity.IsActive != isActive)
        {
            activity.IsActive = isActive;
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>
    /// Moves an activity one place up or down, next to its neighbour in the list the admin sees
    /// (without the inactive ones when <paramref name="includeInactive"/> is false), and renumbers the list 10, 20, 30...
    /// </summary>
    public async Task MoveAsync(int id, bool up, bool includeInactive, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var all = Ordered(await db.Activities.Where(a => a.AssignedUserId == null).ToListAsync(ct), a => a.SortOrder, a => a.Name, a => a.Id).ToList();
        var visible = includeInactive ? all : all.Where(a => a.IsActive).ToList();

        var index = visible.FindIndex(a => a.Id == id);
        if (index < 0)
        {
            throw new DomainException("Činnost nebyla nalezena.");
        }

        var neighbourIndex = up ? index - 1 : index + 1;
        if (neighbourIndex >= 0 && neighbourIndex < visible.Count)
        {
            var a = all.IndexOf(visible[index]);
            var b = all.IndexOf(visible[neighbourIndex]);
            (all[a], all[b]) = (all[b], all[a]);
        }

        // Renumbering also settles any ties, so a move always has a visible effect.
        for (var i = 0; i < all.Count; i++)
        {
            all[i].SortOrder = (i + 1) * SortOrderStep;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Deletes an activity that nobody has ever logged. Otherwise deactivation is the way.</summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var activity = await FindAsync(db, id, ct);

        var entries = await db.ActivityCompletions.CountAsync(c => c.ActivityId == id, ct);
        if (entries > 0)
        {
            throw new DomainException(
                $"Činnost „{activity.Name}“ už má záznamy ({entries}), proto ji nelze smazat. Deaktivujte ji místo toho.");
        }

        db.Activities.Remove(activity);
        await db.SaveChangesAsync(ct);
    }

    // ---- helpers ----

    private static async Task<Activity> FindAsync(ApplicationDbContext db, int id, CancellationToken ct) =>
        await db.Activities.FirstOrDefaultAsync(a => a.Id == id && a.AssignedUserId == null, ct)
        ?? throw new DomainException("Činnost nebyla nalezena.");

    private static async Task<int> NextSortOrderAsync(ApplicationDbContext db, CancellationToken ct) =>
        (await db.Activities.Where(a => a.AssignedUserId == null).MaxAsync(a => (int?)a.SortOrder, ct) ?? 0) + SortOrderStep;

    /// <summary>
    /// Names are unique ignoring case. Checked here, in memory, so it behaves the same in every database
    /// (the unique index is only the safety net for two admins saving at the same moment).
    /// </summary>
    private static async Task EnsureNameIsFreeAsync(ApplicationDbContext db, string name, int? exceptId, CancellationToken ct)
    {
        var existing = await db.Activities
            .Where(a => a.Id != exceptId && a.AssignedUserId == null)
            .Select(a => a.Name)
            .ToListAsync(ct);

        if (existing.Any(n => CzechNames.Equals(n, name)))
        {
            throw DuplicateName(name);
        }
    }

    private static async Task SaveAsync(ApplicationDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw ChangedMeanwhile();
        }
        catch (DbUpdateException ex) when (IsDuplicateName(ex))
        {
            var name = db.ChangeTracker.Entries<Activity>().Select(e => e.Entity.Name).FirstOrDefault() ?? string.Empty;
            throw DuplicateName(name);
        }
    }

    private static bool IsDuplicateName(DbUpdateException ex) =>
        ex.ToString().Contains("IX_Activities_Name", StringComparison.Ordinal)        // SQL Server
        || ex.ToString().Contains("UNIQUE constraint failed: Activities.Name", StringComparison.Ordinal); // SQLite (tests)

    private static DomainException ChangedMeanwhile() =>
        new("Činnost byla mezitím změněna jiným správcem nebo smazána. Načtěte ji znovu.");

    private static DomainException DuplicateName(string name) => new($"Činnost „{name}“ už existuje.");

    internal static ActivityInput Validate(ActivityInput input)
    {
        var name = input.Name?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new DomainException("Zadejte název činnosti.");
        }

        if (name.Length > Activity.NameMaxLength)
        {
            throw new DomainException($"Název může mít nejvýše {Activity.NameMaxLength} znaků.");
        }

        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (description is { Length: > Activity.DescriptionMaxLength })
        {
            throw new DomainException($"Popis může mít nejvýše {Activity.DescriptionMaxLength} znaků.");
        }

        if (input.StoryPoints is < Activity.MinStoryPoints or > Activity.MaxStoryPoints)
        {
            throw new DomainException($"Body musí být celé číslo od {Activity.MinStoryPoints} do {Activity.MaxStoryPoints}.");
        }

        var icon = string.IsNullOrWhiteSpace(input.Icon) ? null : input.Icon.Trim();
        if (icon is not null && !ActivityIcons.IsKnown(icon))
        {
            throw new DomainException("Neznámá ikona.");
        }

        if (input.SortOrder is < 0 or > MaxSortOrder)
        {
            throw new DomainException($"Pořadí musí být číslo od 0 do {MaxSortOrder}.");
        }

        return input with { Name = name, Description = description, Icon = icon };
    }

    /// <summary>List order: sort order, then name in Czech alphabetical order, then id (so it is always the same).</summary>
    private static List<T> Ordered<T>(IEnumerable<T> items, Func<T, int> sortOrder, Func<T, string> name, Func<T, int> id) =>
        [.. items.OrderBy(sortOrder).ThenBy(name, CzechNames).ThenBy(id)];

    private static ActivityListItem ToItem(Activity a, int completionCount) =>
        new(a.Id, a.Name, a.Description, a.StoryPoints, a.Icon, a.IsActive, a.SortOrder, completionCount, a.Version);
}
