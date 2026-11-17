namespace HomeImprovements.Web.Domain;

/// <summary>Application-wide settings. The table always holds exactly one row with <see cref="SingletonId"/>.</summary>
public class AppSettings
{
    public const int SingletonId = 1;
    public const int DefaultWeeklyLimit = 20;
    public const int MinWeeklyLimit = 1;
    public const int MaxWeeklyLimit = 1000;
    public const string DefaultTimeZoneId = "Europe/Prague";
    public const int TimeZoneIdMaxLength = 64;

    public int Id { get; set; } = SingletonId;

    /// <summary>Weekly story point target for every member.</summary>
    public int WeeklyLimitStoryPoints { get; set; } = DefaultWeeklyLimit;

    /// <summary>Time zone that defines the week (Monday 00:00 to next Monday 00:00).</summary>
    public string TimeZoneId { get; set; } = DefaultTimeZoneId;
}
