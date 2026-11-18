using System.Collections.Concurrent;

namespace HomeImprovements.Web.Services;

/// <summary>
/// Finds a time zone by its IANA name ("Europe/Prague") or its Windows name ("Central Europe Standard Time").
/// Which of the two a machine knows depends on the OS and on whether ICU is available, so both are tried.
/// </summary>
public static class TimeZones
{
    private static readonly ConcurrentDictionary<string, TimeZoneInfo> Cache = new();

    public static TimeZoneInfo Find(string id) => Cache.GetOrAdd(id, Lookup);

    private static TimeZoneInfo Lookup(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId))
            {
                return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
            }

            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var ianaId))
            {
                return TimeZoneInfo.FindSystemTimeZoneById(ianaId);
            }

            // Without ICU the conversion is unavailable; Prague is the household's zone, so cover it by hand.
            if (id is "Europe/Prague" or "Europe/Bratislava")
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");
            }

            throw;
        }
    }
}
