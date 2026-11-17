namespace HomeImprovements.Web.Ui;

public static class CzechPlural
{
    /// <summary>"1 story point", "2 story pointy", "5 story pointů".</summary>
    public static string StoryPoints(int count) => $"{count} {StoryPointsWord(count)}";

    /// <summary>"1 záznam", "3 záznamy", "5 záznamů".</summary>
    public static string Entries(int count) => $"{count} {Math.Abs(count) switch
    {
        1 => "záznam",
        >= 2 and <= 4 => "záznamy",
        _ => "záznamů",
    }}";

    private static string StoryPointsWord(int count) => Math.Abs(count) switch
    {
        1 => "story point",
        >= 2 and <= 4 => "story pointy",
        _ => "story pointů",
    };
}
