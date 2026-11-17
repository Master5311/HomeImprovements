using HomeImprovements.Web.Services;
using HomeImprovements.Web.Ui;

namespace HomeImprovements.Tests.Services;

public class PasswordGeneratorTests
{
    [Fact]
    public void Generated_AlwaysSatisfiesThePasswordPolicy()
    {
        for (var i = 0; i < 500; i++)
        {
            var password = PasswordGenerator.Generate();

            Assert.Equal(PasswordGenerator.DefaultLength, password.Length);
            Assert.Contains(password, char.IsDigit);
            Assert.Contains(password, char.IsLower);
            Assert.Contains(password, char.IsUpper);
        }
    }

    [Fact]
    public void Generated_AvoidsConfusableCharacters()
    {
        var all = string.Concat(Enumerable.Range(0, 300).Select(_ => PasswordGenerator.Generate()));

        Assert.DoesNotContain(all, c => "0O1lI".Contains(c));
    }

    [Fact]
    public void Generated_PasswordsDiffer()
    {
        var passwords = Enumerable.Range(0, 200).Select(_ => PasswordGenerator.Generate()).ToHashSet();

        Assert.Equal(200, passwords.Count);
    }

    [Fact]
    public void Generated_HonoursTheRequestedLength()
    {
        Assert.Equal(20, PasswordGenerator.Generate(20).Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => PasswordGenerator.Generate(7));
    }
}

public class DateTimeDisplayTests
{
    [Fact]
    public void Winter_IsOneHourAheadOfUtc_AndLateEveningRollsIntoTheNextDay()
    {
        var utc = new DateTime(2026, 11, 17, 23, 30, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 11, 18, 0, 30, 0), DateTimeDisplay.ToLocal(utc));
        Assert.Equal("18. 11. 2026", DateTimeDisplay.FormatDate(utc));
    }

    [Fact]
    public void Summer_IsTwoHoursAheadOfUtc()
    {
        var utc = new DateTime(2026, 7, 1, 22, 30, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 7, 2, 0, 30, 0), DateTimeDisplay.ToLocal(utc));
    }

    [Fact]
    public void ValueWithoutKind_IsTreatedAsUtc()
    {
        var unspecified = new DateTime(2026, 11, 17, 12, 0, 0, DateTimeKind.Unspecified);

        Assert.Equal(new DateTime(2026, 11, 17, 13, 0, 0), DateTimeDisplay.ToLocal(unspecified));
    }
}
