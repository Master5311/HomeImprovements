namespace HomeImprovements.Web.Security;

public static class AppRoles
{
    public const string Admin = "Admin";
}

public static class AppPolicies
{
    /// <summary>Pages and operations reserved for administrators.</summary>
    public const string AdminOnly = nameof(AdminOnly);
}

public static class AppClaimTypes
{
    /// <summary>The user's display name, added to the sign-in cookie so the UI doesn't need a database call.</summary>
    public const string DisplayName = "hi:display_name";
}
