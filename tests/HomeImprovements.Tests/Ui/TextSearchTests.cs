using HomeImprovements.Web.Ui;

namespace HomeImprovements.Tests.Ui;

public class TextSearchTests
{
    [Theory]
    [InlineData("Vaření", "vareni")]          // ř
    [InlineData("Žehlení", "zehleni")]        // ž, í
    [InlineData("Činnost", "cinnost")]        // č
    [InlineData("Úklid koupelny", "uklid")]   // Ú
    [InlineData("Šátek", "satek")]            // š, á
    [InlineData("Jana Nováková", "novakova")]
    [InlineData("Mytí nádobí", "NADOBI")]     // case
    [InlineData("Žluťoučký kůň", "zlutoucky kun")] // ť, ů, ý, ň
    [InlineData("Vysávání", "vysávání")]      // with the marks typed as well
    [InlineData("Venčení psa", "venc")]       // part of a word
    [InlineData("Venčení psa", "ČENÍ")]       // with marks and in the middle
    public void FindsTheText_WithOrWithoutDiacritics_InAnyCase(string text, string term)
    {
        Assert.True(TextSearch.Contains(text, term));
    }

    [Theory]
    [InlineData("Vaření", "vareny")]
    [InlineData("Vaření", "zehleni")]
    [InlineData("Mytí nádobí", "nadobi mytí")]  // not a word search, a plain "contains"
    public void DoesNotFindWhatIsNotThere(string text, string term)
    {
        Assert.False(TextSearch.Contains(text, term));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyTerm_MatchesEverything(string? term)
    {
        Assert.True(TextSearch.Contains("Vaření", term));
        Assert.True(TextSearch.Contains(null, term));
    }

    [Fact]
    public void NoText_MatchesNothing_ForARealTerm()
    {
        Assert.False(TextSearch.Contains(null, "a"));
    }

    [Fact]
    public void SpacesAroundTheTerm_AreIgnored()
    {
        Assert.True(TextSearch.Contains("Vaření", "  vareni "));
    }
}
