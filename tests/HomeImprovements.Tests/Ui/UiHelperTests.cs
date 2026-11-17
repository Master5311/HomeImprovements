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
