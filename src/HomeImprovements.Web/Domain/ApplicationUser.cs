using Microsoft.AspNetCore.Identity;

namespace HomeImprovements.Web.Domain;

/// <summary>A family member account (ASP.NET Core Identity user).</summary>
public class ApplicationUser : IdentityUser
{
    public const int DisplayNameMaxLength = 100;

    /// <summary>Name shown everywhere in the UI instead of the e-mail address.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Inactive users can't sign in and are hidden from the current overview.</summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }

    public ICollection<ActivityCompletion> Completions { get; set; } = [];
}
