namespace HomeImprovements.Web.Ui;

public static class CzechPlural
{
    /// <summary>"1 story point", "2 story pointy", "5 story pointů".</summary>
    public static string StoryPoints(int count) => $"{count} {StoryPointsWord(count)}";

    private static string StoryPointsWord(int count) => Math.Abs(count) switch
    {
        1 => "story point",
        >= 2 and <= 4 => "story pointy",
        _ => "story pointů",
    };
}
