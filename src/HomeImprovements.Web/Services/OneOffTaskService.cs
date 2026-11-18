using System.Globalization;
using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

/// <summary>A one-off task as the admin list shows it. <see cref="IsCompleted"/> tasks have an entry in the history.</summary>
public sealed record OneOffTaskItem(
    int Id,
    string UserId,
    string UserName,
    string? CreatedByName,
    string Name,
    string? Description,
    int StoryPoints,
    string? Icon,
    DateTime CreatedAtUtc,
    bool IsCompleted,
    Guid Version);

/// <summary>The editable fields of a one-off task.</summary>
public sealed record OneOffTaskInput(string UserId, string Name, string? Description, int StoryPoints, string? Icon);

/// <summary>
/// One-off tasks: a job for one member, set by another member (or an admin). The member sees it on top of the activities when recording,
/// completing it records an ordinary entry (with the task's points) and takes it off the list.
/// Any member can set a task; listing, editing and deleting are for admins.
/// A task is an <see cref="Activity"/> with an assigned user, so history and points work as for any other activity.
/// </summary>
public sealed class OneOffTaskService(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AdminGuard guard,
    TimeProvider time)
{
    private static readonly StringComparer Czech = StringComparer.Create(CultureInfo.GetCultureInfo("cs-CZ"), ignoreCase: true);

    /// <summary>Open tasks first (the oldest on top, as the member sees them), then the completed ones, the newest first.</summary>
    public async Task<IReadOnlyList<OneOffTaskItem>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var rows = await db.Activities
            .AsNoTracking()
            .Where(a => a.AssignedUserId != null)
            .Select(a => new OneOffTaskItem(
                a.Id, a.AssignedUserId!, a.AssignedUser!.DisplayName, a.CreatedByUser == null ? null : a.CreatedByUser.DisplayName, a.Name, a.Description, a.StoryPoints, a.Icon,
                a.CreatedAtUtc, a.Completions.Any(), a.Version))
            .ToListAsync(ct);

        return [.. rows.Where(r => !r.IsCompleted).OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.Id),
                .. rows.Where(r => r.IsCompleted).OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id)];
    }

    /// <summary>The active members a task can be given to. Open to every signed-in user.</summary>
    public async Task<IReadOnlyList<UserChoice>> GetUserChoicesAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireActiveUserAsync(db, ct);

        var users = await db.Users.AsNoTracking()
            .Where(u => u.IsActive)
            .Select(u => new UserChoice(u.Id, u.DisplayName, u.IsActive))
            .ToListAsync(ct);

        return [.. users.OrderBy(u => u.Name, Czech)];
    }

    /// <summary>Any active member may set a task for any active member (or themselves).</summary>
    public async Task<OneOffTaskItem> CreateAsync(OneOffTaskInput input, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var creatorId = await guard.RequireActiveUserAsync(db, ct);

        var clean = Validate(input);
        await EnsureUserAsync(db, clean.UserId, ct);

        var task = new Activity
        {
            AssignedUserId = clean.UserId,
            CreatedByUserId = creatorId,
            Name = clean.Name,
            Description = clean.Description,
            StoryPoints = clean.StoryPoints,
            Icon = clean.Icon,
            IsActive = true,
            CreatedAtUtc = time.GetUtcNow().UtcDateTime,
        };
        db.Activities.Add(task);
        await db.SaveChangesAsync(ct);

        return await LoadAsync(db, task.Id, ct);
    }

    /// <summary>Changes any field of an open task. <paramref name="version"/> is the one the admin saw.</summary>
    public async Task<OneOffTaskItem> UpdateAsync(int id, OneOffTaskInput input, Guid version, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var task = await FindAsync(db, id, version, ct);
        var clean = Validate(input);
        await EnsureUserAsync(db, clean.UserId, ct);

        if (await db.ActivityCompletions.AnyAsync(c => c.ActivityId == id, ct))
        {
            throw new DomainException("Splněný úkol už nelze upravit.");
        }

        task.AssignedUserId = clean.UserId;
        task.Name = clean.Name;
        task.Description = clean.Description;
        task.StoryPoints = clean.StoryPoints;
        task.Icon = clean.Icon;
        await SaveAsync(db, ct);

        return await LoadAsync(db, id, ct);
    }

    /// <summary>Deletes an open task. A completed one stays, because its entry is part of the history.</summary>
    public async Task DeleteAsync(int id, Guid version, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var task = await FindAsync(db, id, version, ct);
        if (await db.ActivityCompletions.AnyAsync(c => c.ActivityId == id, ct))
        {
            throw new DomainException("Splněný úkol nelze smazat, je součástí historie.");
        }

        db.Activities.Remove(task);
        await SaveAsync(db, ct);
    }

    // ---- helpers ----

    private static async Task<Activity> FindAsync(ApplicationDbContext db, int id, Guid version, CancellationToken ct)
    {
        var task = await db.Activities.FirstOrDefaultAsync(a => a.Id == id && a.AssignedUserId != null, ct)
            ?? throw ChangedMeanwhile();

        if (task.Version != version)
        {
            throw ChangedMeanwhile();
        }

        db.Entry(task).Property(a => a.Version).OriginalValue = version; // the database checks it again on save
        return task;
    }

    private static async Task EnsureUserAsync(ApplicationDbContext db, string userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new DomainException("Uživatel nebyl nalezen.");
        if (!user.IsActive)
        {
            throw new DomainException($"Úkol nelze přiřadit deaktivovanému uživateli {user.DisplayName}.");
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
    }

    private static OneOffTaskInput Validate(OneOffTaskInput input)
    {
        if (string.IsNullOrWhiteSpace(input.UserId))
        {
            throw new DomainException("Vyberte uživatele.");
        }

        var clean = ActivityService.Validate(new ActivityInput(input.Name, input.Description, input.StoryPoints, input.Icon, null));
        return new OneOffTaskInput(input.UserId, clean.Name, clean.Description, clean.StoryPoints, clean.Icon);
    }

    private static async Task<OneOffTaskItem> LoadAsync(ApplicationDbContext db, int id, CancellationToken ct) =>
        await db.Activities.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new OneOffTaskItem(
                a.Id, a.AssignedUserId!, a.AssignedUser!.DisplayName, a.CreatedByUser == null ? null : a.CreatedByUser.DisplayName, a.Name, a.Description, a.StoryPoints, a.Icon,
                a.CreatedAtUtc, a.Completions.Any(), a.Version))
            .SingleAsync(ct);

    private static DomainException ChangedMeanwhile() =>
        new("Úkol byl mezitím změněn nebo smazán, načtěte jej znovu.");
}
