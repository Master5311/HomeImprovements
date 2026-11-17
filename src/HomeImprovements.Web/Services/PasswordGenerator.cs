using System.Security.Cryptography;

namespace HomeImprovements.Web.Services;

/// <summary>
/// Random passwords an admin can read out or copy. Easily confused characters (0/O, 1/l/I) are left out,
/// and the result always satisfies the password policy (length, a digit, a lowercase letter).
/// </summary>
public static class PasswordGenerator
{
    public const int DefaultLength = 12;

    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Digits = "23456789";
    private const string All = Lower + Upper + Digits;

    public static string Generate(int length = DefaultLength)
    {
        if (length < 8)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "A password needs at least 8 characters.");
        }

        var chars = new List<char>(length)
        {
            Pick(Lower), Pick(Lower), Pick(Upper), Pick(Digits), Pick(Digits),
        };

        while (chars.Count < length)
        {
            chars.Add(Pick(All));
        }

        // Fisher-Yates, so the guaranteed characters aren't always at the start.
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string([.. chars]);
    }

    private static char Pick(string alphabet) => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
}
