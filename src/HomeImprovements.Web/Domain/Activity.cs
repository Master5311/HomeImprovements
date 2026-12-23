namespace HomeImprovements.Web.Domain;

/// <summary>A household activity worth a number of story points.</summary>
public class Activity : IVersioned
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;
    public const int IconMaxLength = 100;
    public const int MinStoryPoints = 1;
    public const int MaxStoryPoints = 100;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Value of the activity, 1–100 SP.</summary>
    public int StoryPoints { get; set; }

    /// <summary>Key of a Material icon, e.g. "CleaningServices" (mapped to an SVG in Step 06).</summary>
    public string? Icon { get; set; }

    /// <summary>Inactive activities are hidden from the dropdown but keep their history.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Order in the dropdown (ascending).</summary>
    public int SortOrder { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Set for a one-off task: it belongs to this one member only and is not part of the regular list. It is deactivated
    /// when the member completes it (the entry is then an ordinary one in the history) and active again if that is undone.
    /// </summary>
    public string? AssignedUserId { get; set; }
    public ApplicationUser? AssignedUser { get; set; }

    /// <summary>Who set a one-off task (any member). Null for regular activities.</summary>
    public string? CreatedByUserId { get; set; }
    public ApplicationUser? CreatedByUser { get; set; }

    public bool IsOneOff => AssignedUserId is not null;

    /// <summary>An optional picture of a one-off task.</summary>
    public TaskImage? Image { get; set; }

    /// <summary>
    /// When the author of a one-off task acknowledged on the dashboard that it was done. Null while the notice is
    /// still shown (or the task is open); cleared again when the completion is undone, so a new completion is announced again.
    /// </summary>
    public DateTime? CompletionSeenAtUtc { get; set; }

    /// <summary>Changes on every save, so two admins editing at once are noticed. See <see cref="IVersioned"/>.</summary>
    public Guid Version { get; set; }

    public ICollection<ActivityCompletion> Completions { get; set; } = [];
}
