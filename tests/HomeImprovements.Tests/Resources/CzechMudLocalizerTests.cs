using HomeImprovements.Web.Resources;

namespace HomeImprovements.Tests.Resources;

public class CzechMudLocalizerTests
{
    private readonly CzechMudLocalizer _localizer = new();

    [Fact]
    public void KnownKey_ReturnsCzechText()
    {
        var text = _localizer["MudFormComponent_Required"];

        Assert.False(text.ResourceNotFound);
        Assert.Equal("Povinné pole", text.Value);
    }

    [Fact]
    public void KnownKeyWithArguments_FormatsText()
    {
        var text = _localizer["MudDataGridPager_InfoFormat", 1, 10, 42];

        Assert.Equal("1–10 z 42", text.Value);
    }

    [Fact]
    public void UnknownKey_ReportsNotFound_SoMudBlazorFallsBackToEnglish()
    {
        var text = _localizer["Some_Unknown_Key"];

        Assert.True(text.ResourceNotFound);
    }
}
