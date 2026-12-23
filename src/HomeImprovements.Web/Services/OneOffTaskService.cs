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
    Guid Version,
    int? ImageId = null);

/// <summary>The editable fields of a one-off task.</summary>
public sealed record OneOffTaskInput(string UserId, string Name, string? Description, int StoryPoints, string? Icon);

/// <summary>A picture picked for a task: the bytes as uploaded and the name of the original file.</summary>
public sealed record TaskImageUpload(byte[] Data, string? FileName);

/// <summary>An open task of the signed-in member, for the dashboard.</summary>
public sealed record MyTask(
    int Id,
    string Name,
    string? Description,
    int StoryPoints,
    string? Icon,
    string? CreatedByName,
    DateTime CreatedAtUtc,
    int? ImageId);

/// <summary>"Petr has done the task you set" — shown to the task's author until acknowledged.</summary>
public sealed record TaskDoneNotice(int TaskId, string TaskName, int StoryPoints, string? Icon, string DoneByName, DateTime CompletedAtUtc);

/// <summary>A task's picture, ready to be sent to the browser.</summary>
public sealed record TaskImageFile(int ImageId, byte[] Data, string ContentType, string FileName);

/// <summary>
/// One-off tasks: a job for one member, set by another member (or an admin). The member sees it on the dashboard and on top
/// of the activities when recording; completing it records an ordinary entry (with the task's points) and takes it off the list.
/// A task may carry a description and one picture. When it is done, its author is told on the dashboard until they acknowledge it.
/// Any member can set a task; listing, editing and deleting are for admins.
/// A task is an <see cref="Activity"/> with an assigned user, so history and points work as for any other activity.
/// </summary>
public sealed class OneOffTaskService(
    IDbContextFactory<ApplicationDbContext> dbFactory,
    AdminGuard guard,
    TimeProvider time,
    OverviewNotifier notifier)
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
                a.CreatedAtUtc, a.Completions.Any(), a.Version, a.Image == null ? null : a.Image.Id))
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

    /// <summary>Any active member may set a task for any active member (or themselves), optionally with a picture.</summary>
    public async Task<OneOffTaskItem> CreateAsync(OneOffTaskInput input, TaskImageUpload? image = null, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var creatorId = await guard.RequireActiveUserAsync(db, ct);

        var clean = Validate(input);
        var now = time.GetUtcNow().UtcDateTime;
        var picture = image is null ? null : PrepareImage(image, now);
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
            CreatedAtUtc = now,
            Image = picture,
        };
        db.Activities.Add(task);
        await db.SaveChangesAsync(ct);
        notifier.NotifyChanged(); // the member's open dashboard shows the new task

        return await LoadAsync(db, task.Id, ct);
    }

    /// <summary>
    /// Changes any field of an open task. <paramref name="version"/> is the one the admin saw. The picture is replaced by
    /// <paramref name="newImage"/>, removed with <paramref name="removeImage"/>, and otherwise kept.
    /// </summary>
    public async Task<OneOffTaskItem> UpdateAsync(
        int id, OneOffTaskInput input, Guid version, TaskImageUpload? newImage = null, bool removeImage = false, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await guard.RequireAdminAsync(db, ct);

        var task = await FindAsync(db, id, version, ct);
        var clean = Validate(input);
        var now = time.GetUtcNow().UtcDateTime;
        var picture = newImage is null ? null : PrepareImage(newImage, now);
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

        // A new picture gets a new id, so browsers never show a cached old one.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (picture is not null || removeImage)
        {
            await db.TaskImages.Where(i => i.ActivityId == id).ExecuteDeleteAsync(ct);
        }

        if (picture is not null)
        {
            picture.ActivityId = id;
            db.TaskImages.Add(picture);
        }

        await SaveAsync(db, ct);
        await transaction.CommitAsync(ct);
        notifier.NotifyChanged();

        return await LoadAsync(db, id, ct);
    }

    /// <summary>Deletes an open task (and its picture). A completed one stays, because its entry is part of the history.</summary>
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
        notifier.NotifyChanged();
    }

    // ---- the member's side ----

    /// <summary>The signed-in member's open tasks, the oldest first.</summary>
    public async Task<IReadOnlyList<MyTask>> GetMyOpenTasksAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        return await db.Activities
            .AsNoTracking()
            .Where(a => a.AssignedUserId == userId && a.IsActive && !a.Completions.Any())
            .OrderBy(a => a.CreatedAtUtc).ThenBy(a => a.Id)
            .Select(a => new MyTask(
                a.Id, a.Name, a.Description, a.StoryPoints, a.Icon,
                a.CreatedByUser == null ? null : a.CreatedByUser.DisplayName,
                a.CreatedAtUtc,
                a.Image == null ? null : a.Image.Id))
            .ToListAsync(ct);
    }

    /// <summary>
    /// A task's picture, for the member it is assigned to, its author and admins. Null when there is no picture
    /// or the caller may not see it (the two are not told apart, so nobody can probe for other people's tasks).
    /// </summary>
    public async Task<TaskImageFile?> GetImageAsync(int taskId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        var owners = await db.Activities.AsNoTracking()
            .Where(a => a.Id == taskId && a.AssignedUserId != null)
            .Select(a => new { a.AssignedUserId, a.CreatedByUserId })
            .FirstOrDefaultAsync(ct);
        if (owners is null)
        {
            return null;
        }

        var allowed = owners.AssignedUserId == userId || owners.CreatedByUserId == userId || await AdminGuard.IsAdminAsync(db, userId, ct);
        if (!allowed)
        {
            return null;
        }

        return await db.TaskImages.AsNoTracking()
            .Where(i => i.ActivityId == taskId)
            .Select(i => new TaskImageFile(i.Id, i.Data, i.ContentType, i.FileName))
            .FirstOrDefaultAsync(ct);
    }

    // ---- the author's side ----

    /// <summary>
    /// Tasks the signed-in member set for somebody else that have been done and not yet acknowledged, the earliest first.
    /// A task someone set for themselves is not announced.
    /// </summary>
    public async Task<IReadOnlyList<TaskDoneNotice>> GetDoneNoticesAsync(CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);

        var rows = await db.Activities
            .AsNoTracking()
            .Where(a => a.CreatedByUserId == userId
                        && a.AssignedUserId != null
                        && a.AssignedUserId != userId
                        && a.CompletionSeenAtUtc == null
                        && a.Completions.Any())
            .Select(a => new
            {
                a.Id,
                a.Name,
                a.StoryPoints,
                a.Icon,
                Completion = a.Completions.OrderBy(c => c.CompletedAtUtc).Select(c => new { c.User.DisplayName, c.CompletedAtUtc }).First(),
            })
            .ToListAsync(ct);

        return [.. rows
            .Select(r => new TaskDoneNotice(r.Id, r.Name, r.StoryPoints, r.Icon, r.Completion.DisplayName, r.Completion.CompletedAtUtc))
            .OrderBy(n => n.CompletedAtUtc).ThenBy(n => n.TaskId)];
    }

    /// <summary>The author has seen that the task was done: the notice goes away. Anything else is ignored.</summary>
    public async Task AcknowledgeDoneAsync(int taskId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var userId = await guard.RequireActiveUserAsync(db, ct);
        DateTime? now = time.GetUtcNow().UtcDateTime;

        // A direct update: the task's version is for admin edits and stays as it is.
        var changed = await db.Activities
            .Where(a => a.Id == taskId && a.CreatedByUserId == userId && a.CompletionSeenAtUtc == null && a.Completions.Any())
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.CompletionSeenAtUtc, now), ct);

        if (changed > 0)
        {
            notifier.NotifyChanged(); // the author's other open tabs drop the notice too
        }
    }

    // ---- helpers ----

    /// <summary>Checks the size and the real format of an uploaded picture.</summary>
    internal static TaskImage PrepareImage(TaskImageUpload upload, DateTime nowUtc)
    {
        if (upload.Data.Length == 0)
        {
            throw new DomainException("Obrázek je prázdný.");
        }

        if (upload.Data.Length > TaskImage.MaxBytes)
        {
            throw new DomainException($"Obrázek je příliš velký, nejvýše {TaskImage.MaxBytes / (1024 * 1024)} MB.");
        }

        var format = TaskImageFormat.Detect(upload.Data) ?? throw new DomainException(TaskImageFormat.RefusedMessage);

        return new TaskImage
        {
            ContentType = format.ContentType,
            FileName = TaskImageFormat.CleanFileName(upload.FileName, format.Extension),
            Data = upload.Data,
            SizeBytes = upload.Data.Length,
            CreatedAtUtc = nowUtc,
        };
    }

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
                a.CreatedAtUtc, a.Completions.Any(), a.Version, a.Image == null ? null : a.Image.Id))
            .SingleAsync(ct);

    private static DomainException ChangedMeanwhile() =>
        new("Úkol byl mezitím změněn nebo smazán, načtěte jej znovu.");
}
