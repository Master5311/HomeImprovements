namespace HomeImprovements.Web.Domain;

/// <summary>A record that a user finished an activity.</summary>
public class ActivityCompletion : IVersioned
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;
    public ApplicationUser User { get; set; } = null!;

    public int ActivityId { get; set; }
    public Activity Activity { get; set; } = null!;

    /// <summary>Copied from <see cref="Domain.Activity.StoryPoints"/> when the entry is created,
    /// so later changes to the activity don't rewrite history.</summary>
    public int StoryPoints { get; set; }

    /// <summary>When the activity was finished (UTC). May be an earlier day of the current week.</summary>
    public DateTime CompletedAtUtc { get; set; }

    /// <summary>When the entry was recorded (UTC). Drives the same-day undo rule.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Set when an admin edits the entry.</summary>
    public DateTime? ModifiedAtUtc { get; set; }

    /// <summary>The admin who last edited the entry.</summary>
    public string? ModifiedByUserId { get; set; }
    public ApplicationUser? ModifiedByUser { get; set; }

    public const int NoteMaxLength = 100;

    /// <summary>An optional note from the admin, visible to the member in their history.</summary>
    public string? Note { get; set; }

    /// <summary>Changes on every save, so two admins editing at once are noticed. See <see cref="IVersioned"/>.</summary>
    public Guid Version { get; set; }
}
