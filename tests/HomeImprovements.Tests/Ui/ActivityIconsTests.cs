using HomeImprovements.Web.Data;
using HomeImprovements.Web.Ui;

namespace HomeImprovements.Tests.Ui;

public class ActivityIconsTests
{
    [Fact]
    public void Catalogue_OffersAboutThirtyIcons_WithUniqueKeys()
    {
        Assert.InRange(ActivityIcons.All.Count, 28, 40);
        Assert.Equal(ActivityIcons.All.Count, ActivityIcons.All.Select(i => i.Key).Distinct().Count());
    }

    [Fact]
    public void EveryIcon_HasAKeyALabelAndAnImage()
    {
        Assert.All(ActivityIcons.All, icon =>
        {
            Assert.False(string.IsNullOrWhiteSpace(icon.Key));
            Assert.False(string.IsNullOrWhiteSpace(icon.Label));
            Assert.StartsWith("<", icon.Svg, StringComparison.Ordinal); // MudBlazor icons are SVG markup
        });
    }

    [Fact]
    public void EveryStarterActivity_HasAnIconInTheCatalogue()
    {
        // The starter activities are stored with these keys, so they must keep working.
        Assert.All(DbSeeder.StarterActivities, a => Assert.True(ActivityIcons.IsKnown(a.Icon), $"{a.Name}: {a.Icon}"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("NoSuchIcon")]
    [InlineData("cleaningservices")] // keys are case-sensitive, as they are stored
    public void UnknownOrMissingKey_GivesTheFallback(string? key)
    {
        Assert.Same(ActivityIcons.Fallback, ActivityIcons.Get(key));
        Assert.False(ActivityIcons.IsKnown(key));
    }

    [Fact]
    public void KnownKey_GivesItsOwnIcon()
    {
        var icon = ActivityIcons.Get("Pets");

        Assert.Equal("Pets", icon.Key);
        Assert.Equal("Zvířata", icon.Label);
        Assert.NotSame(ActivityIcons.Fallback, icon);
    }

    [Fact]
    public void TheFallback_IsPartOfTheCatalogue_SoItCanBeChosen()
    {
        Assert.True(ActivityIcons.IsKnown(ActivityIcons.Fallback.Key));
    }
}
