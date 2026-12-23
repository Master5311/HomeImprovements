namespace HomeImprovements.Web.Theme;

/// <summary>
/// The static server-rendered pages (login, account) cannot read the browser's localStorage, so the
/// interactive layout also keeps the current theme in this cookie (written by wwwroot/js/theme.js).
/// </summary>
public static class ThemeCookie
{
    public const string Name = "hi-theme";

    public static bool IsDark(HttpContext? context) =>
        string.Equals(context?.Request.Cookies[Name], "dark", StringComparison.Ordinal);
}
