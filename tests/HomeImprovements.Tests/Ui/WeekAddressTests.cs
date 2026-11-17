using HomeImprovements.Web.Ui;

namespace HomeImprovements.Tests.Ui;

public class WeekAddressTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("  ", null)]
    public void NothingInTheAddress_IsAbsent(string? year, string? week)
    {
        Assert.Equal(WeekAddressState.Absent, WeekAddress.Read(year, week, out _, out _));
    }

    [Theory]
    [InlineData("2026", "46", 2026, 46)]
    [InlineData(" 2026 ", " 7 ", 2026, 7)]
    [InlineData("2026", "007", 2026, 7)]
    [InlineData("2026", "99", 2026, 99)]     // a number: whether it is a real week is decided later
    [InlineData("0", "0", 0, 0)]
    public void TwoWholeNumbers_AreValid(string year, string week, int expectedYear, int expectedWeek)
    {
        var state = WeekAddress.Read(year, week, out var y, out var w);

        Assert.Equal(WeekAddressState.Valid, state);
        Assert.Equal((expectedYear, expectedWeek), (y, w));
    }

    [Theory]
    [InlineData("2026", null)]                    // only one part
    [InlineData(null, "46")]
    [InlineData("2026", "")]
    [InlineData("abc", "46")]                     // the address that crashed the page
    [InlineData("2026", "abc")]
    [InlineData("2026", "4.5")]
    [InlineData("2026", "-3")]                    // no signs
    [InlineData("2026", "+3")]
    [InlineData("2 026", "46")]
    [InlineData("2026", "4,6")]
    [InlineData("99999999999", "1")]              // does not fit a number
    [InlineData("2026", "٤٦")]                    // other scripts' digits
    [InlineData("2026", "1e3")]
    public void AnythingElse_IsInvalid(string? year, string? week)
    {
        Assert.Equal(WeekAddressState.Invalid, WeekAddress.Read(year, week, out _, out _));
    }
}
