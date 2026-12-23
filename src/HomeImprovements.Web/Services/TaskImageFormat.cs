namespace HomeImprovements.Web.Services;

/// <summary>
/// Recognises the picture formats a task may carry from their first bytes. The browser's claimed type is never trusted:
/// anything else (SVG, HTML, a renamed file) is refused, so the stored bytes are always safe to serve as an image.
/// </summary>
public static class TaskImageFormat
{
    public const string RefusedMessage = "Obrázek musí být ve formátu JPEG, PNG, WebP nebo GIF.";

    /// <summary>The content type and file extension of a supported picture, or null.</summary>
    public static (string ContentType, string Extension)? Detect(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
        {
            return ("image/jpeg", ".jpg");
        }

        if (data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return ("image/png", ".png");
        }

        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8))
        {
            return ("image/gif", ".gif");
        }

        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
        {
            return ("image/webp", ".webp");
        }

        return null;
    }

    /// <summary>
    /// A safe download name: no folders, no odd characters, limited length, and the extension of the real format
    /// (a photo shrunk in the browser becomes a JPEG even if it was picked as .heic).
    /// </summary>
    public static string CleanFileName(string? fileName, string extension)
    {
        var name = Path.GetFileNameWithoutExtension(Path.GetFileName(fileName ?? string.Empty)).Trim();
        var invalid = Path.GetInvalidFileNameChars();
        name = new string([.. name.Select(c => char.IsControl(c) || invalid.Contains(c) || c is '"' or ';' ? '_' : c)]).Trim('.', ' ');

        if (name.Length == 0)
        {
            name = "obrazek";
        }

        var maxBaseLength = TaskImage.FileNameMaxLength - extension.Length;
        return (name.Length > maxBaseLength ? name[..maxBaseLength] : name) + extension;
    }
}
