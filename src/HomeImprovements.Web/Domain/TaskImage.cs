namespace HomeImprovements.Web.Domain;

/// <summary>
/// The one picture a one-off task may carry (a photo of what needs doing). Kept in its own table, so listing tasks
/// never loads the bytes; it is deleted together with its task.
/// </summary>
public class TaskImage
{
    /// <summary>The largest picture that is stored. The browser shrinks photos before uploading, so this is rarely reached.</summary>
    public const int MaxBytes = 5 * 1024 * 1024;

    /// <summary>The largest file the browser may hand over when it cannot shrink the picture itself.</summary>
    public const long MaxUploadBytes = 20 * 1024 * 1024;

    /// <summary>Photos are shrunk in the browser to fit this many pixels on the longer side.</summary>
    public const int MaxDimension = 1920;

    public const int FileNameMaxLength = 200;
    public const int ContentTypeMaxLength = 50;

    public int Id { get; set; }

    public int ActivityId { get; set; }
    public Activity Activity { get; set; } = null!;

    /// <summary>Found from the bytes themselves (JPEG, PNG, WebP or GIF), never taken from the browser.</summary>
    public string ContentType { get; set; } = string.Empty;

    /// <summary>The name offered when the picture is downloaded.</summary>
    public string FileName { get; set; } = string.Empty;

    public byte[] Data { get; set; } = [];

    public int SizeBytes { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
