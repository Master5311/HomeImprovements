using HomeImprovements.Web.Ui;

namespace HomeImprovements.Tests.Ui;

public class UserAvatarHelperTests
{
    [Theory]
    [InlineData("Jana Nováková", "JN")]
    [InlineData("  petr   karel  novák ", "PN")]   // first and last word
    [InlineData("Ema", "EM")]                       // one word: first two letters
    [InlineData("Žofie", "ŽO")]
    [InlineData("á", "Á")]
    [InlineData("J", "J")]
    [InlineData("😀 Tom", "😀T")]                    // an emoji is one character, not two halves
    [InlineData("", "?")]
    [InlineData("   ", "?")]
    [InlineData(null, "?")]
    public void Initials(string? name, string expected)
    {
        Assert.Equal(expected, UserAvatarHelper.GetInitials(name));
    }

    [Fact]
    public void Color_IsStableForTheSameUser()
    {
        Assert.Equal(UserAvatarHelper.GetColor("user-1"), UserAvatarHelper.GetColor("user-1"));
    }

    [Fact]
    public void Color_IsAlwaysABlueShade_AndDifferentUsersGetDifferentShades()
    {
        var colors = Enumerable.Range(0, 60).Select(i => UserAvatarHelper.GetColor($"user-{i}")).ToList();

        Assert.All(colors, c => Assert.Matches("^#[0-9A-F]{6}$", c));
        Assert.True(colors.Distinct().Count() >= 4, "shades should vary between users");
    }

    [Fact]
    public void Color_HandlesMissingId()
    {
        Assert.Matches("^#[0-9A-F]{6}$", UserAvatarHelper.GetColor(null));
    }
}

public class WeekLabelTests
{
    [Theory]
    [InlineData(2026, 47, "16. 11. – 22. 11. 2026")]
    [InlineData(2026, 46, "9. 11. – 15. 11. 2026")]
    [InlineData(2026, 1, "29. 12. 2025 – 4. 1. 2026")]   // spans New Year: both years
    [InlineData(2026, 53, "28. 12. 2026 – 3. 1. 2027")]
    [InlineData(2026, 14, "30. 3. – 5. 4. 2026")]         // spans a month
    public void FormatWeekRange(int isoYear, int isoWeek, string expected)
    {
        var week = HomeImprovements.Web.Services.WeekCalculator.GetWeek(isoYear, isoWeek, "Europe/Prague");

        Assert.Equal(expected, DateTimeDisplay.FormatWeekRange(week));
    }
}

public class DateLabelTests
{
    private static readonly DateOnly Tuesday = new(2026, 11, 17);

    [Theory]
    [InlineData(2026, 11, 17, "Dnes")]
    [InlineData(2026, 11, 16, "Včera")]
    [InlineData(2026, 11, 15, "Ne 15. 11.")]
    [InlineData(2026, 11, 13, "Pá 13. 11.")]
    [InlineData(2026, 11, 12, "Čt 12. 11.")]
    public void DayChipLabel(int y, int m, int d, string expected)
    {
        Assert.Equal(expected, DateTimeDisplay.DayChipLabel(new DateOnly(y, m, d), Tuesday));
    }

    [Fact]
    public void DayChipLabels_OfAWeek_StartWithMonday()
    {
        var sunday = new DateOnly(2026, 11, 22);
        var labels = Enumerable.Range(0, 7).Select(i => DateTimeDisplay.DayChipLabel(new DateOnly(2026, 11, 16).AddDays(i), sunday)).ToArray();

        Assert.Equal(["Po 16. 11.", "Út 17. 11.", "St 18. 11.", "Čt 19. 11.", "Pá 20. 11.", "Včera", "Dnes"], labels);
    }

    [Theory]
    [InlineData(2026, 11, 16, "pondělí 16. 11.")]
    [InlineData(2026, 11, 17, "úterý 17. 11.")]
    [InlineData(2026, 11, 18, "středu 18. 11.")]   // "na středu", not "na středa"
    [InlineData(2026, 11, 19, "čtvrtek 19. 11.")]
    [InlineData(2026, 11, 20, "pátek 20. 11.")]
    [InlineData(2026, 11, 21, "sobotu 21. 11.")]
    [InlineData(2026, 11, 22, "neděli 22. 11.")]
    public void DayAfterNaPhrase_UsesTheCzechEnding(int y, int m, int d, string expected)
    {
        Assert.Equal(expected, DateTimeDisplay.DayAfterNaPhrase(new DateOnly(y, m, d)));
    }

    [Fact]
    public void LongDay_IsSpelledOutForScreenReaders()
    {
        Assert.Equal("pondělí 16. listopadu", DateTimeDisplay.LongDay(new DateOnly(2026, 11, 16)));
    }

    [Theory]
    [InlineData(2026, 11, 17, 13, 32, "dnes 14:32")]       // 13:32 UTC = 14:32 in Prague
    [InlineData(2026, 11, 17, 8, 5, "dnes 9:05")]
    [InlineData(2026, 11, 16, 8, 10, "včera 9:10")]
    [InlineData(2026, 11, 15, 16, 0, "ne 15. 11. 17:00")]
    [InlineData(2026, 11, 13, 10, 30, "pá 13. 11. 11:30")]
    public void FormatWhen_IsRelativeToToday(int y, int m, int d, int h, int min, string expected)
    {
        var completed = new DateTime(y, m, d, h, min, 0, DateTimeKind.Utc);
        var now = new DateTimeOffset(2026, 11, 17, 15, 0, 0, TimeSpan.Zero); // Tuesday 16:00 in Prague

        Assert.Equal(expected, DateTimeDisplay.FormatWhen(completed, now));
    }

    [Fact]
    public void FormatWhen_JustAfterMidnight_CallsYesterdayYesterday()
    {
        var completed = new DateTime(2026, 11, 17, 21, 30, 0, DateTimeKind.Utc);          // 22:30 Tuesday in Prague
        var now = new DateTimeOffset(2026, 11, 17, 23, 30, 0, TimeSpan.Zero);             // 00:30 Wednesday in Prague

        Assert.Equal("včera 22:30", DateTimeDisplay.FormatWhen(completed, now));
    }
}

public class CzechPluralTests
{
    [Theory]
    [InlineData(1, "1 story point")]
    [InlineData(2, "2 story pointy")]
    [InlineData(4, "4 story pointy")]
    [InlineData(0, "0 story pointů")]
    [InlineData(5, "5 story pointů")]
    [InlineData(20, "20 story pointů")]
    public void StoryPoints(int count, string expected)
    {
        Assert.Equal(expected, CzechPlural.StoryPoints(count));
    }

    [Theory]
    [InlineData(1, "1 záznam")]
    [InlineData(3, "3 záznamy")]
    [InlineData(5, "5 záznamů")]
    [InlineData(12, "12 záznamů")]
    public void Entries(int count, string expected)
    {
        Assert.Equal(expected, CzechPlural.Entries(count));
    }
}
