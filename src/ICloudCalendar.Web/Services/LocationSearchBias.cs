using System.Globalization;

namespace ICloudCalendar.Web.Services;

/// <summary>
/// Steers address autocomplete toward the user's own country so that common street names
/// (for example "Station Road" in the UK) are not crowded out by matches elsewhere in the world.
/// </summary>
public static class LocationSearchBias
{
    /// <summary>Number of candidates requested from the geocoder before local results are ranked first.</summary>
    public const int CandidateLimit = 15;

    private static readonly Dictionary<string, (double Latitude, double Longitude, int Zoom)> CountryCentres =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["GB"] = (54.0, -2.5, 6),
            ["IE"] = (53.4, -8.0, 7),
            ["US"] = (39.8, -98.6, 4),
            ["CA"] = (56.1, -106.3, 4),
            ["AU"] = (-25.3, 133.8, 4),
            ["NZ"] = (-41.0, 174.0, 5),
            ["ZA"] = (-29.0, 24.0, 5),
            ["IN"] = (22.0, 79.0, 4),
            ["PK"] = (30.4, 69.3, 5),
            ["AE"] = (24.3, 54.4, 7),
            ["SG"] = (1.35, 103.8, 10),
            ["DE"] = (51.2, 10.4, 6),
            ["FR"] = (46.6, 2.4, 6),
            ["ES"] = (40.2, -3.7, 6),
            ["IT"] = (42.8, 12.6, 6),
            ["NL"] = (52.2, 5.3, 7),
            ["BE"] = (50.6, 4.6, 8),
            ["CH"] = (46.8, 8.2, 8),
            ["AT"] = (47.6, 14.1, 7),
            ["PT"] = (39.6, -8.0, 7),
            ["SE"] = (62.0, 15.0, 5),
            ["NO"] = (64.5, 12.0, 5),
            ["DK"] = (56.0, 10.0, 7),
            ["FI"] = (64.0, 26.0, 5),
            ["PL"] = (52.0, 19.4, 6),
            ["JP"] = (36.2, 138.3, 5),
            ["BR"] = (-14.2, -51.9, 4),
            ["MX"] = (23.6, -102.6, 5)
        };

    /// <summary>Normalises a browser language tag or region code (en-GB, GB, en_GB) to an ISO 3166 code.</summary>
    public static string? ResolveRegion(string? requested)
    {
        var candidate = requested?.Trim().Replace('_', '-');
        if (string.IsNullOrEmpty(candidate))
        {
            return null;
        }

        // A bare tag is a region only when written as one ("GB"); "en" is a language with no region.
        var hasSeparator = candidate.Contains('-', StringComparison.Ordinal);
        var region = hasSeparator ? candidate[(candidate.LastIndexOf('-') + 1)..] : candidate;
        if (region.Length != 2 || !region.All(char.IsAsciiLetter) || (!hasSeparator && !region.All(char.IsAsciiLetterUpper)))
        {
            return null;
        }

        return region.ToUpperInvariant();
    }

    /// <summary>
    /// The machine's own region from its address or general locale (LC_ADDRESS=en_GB.UTF-8 gives GB).
    /// Preferred over the browser's language, which Linux browsers often leave at en-US.
    /// </summary>
    public static string? MachineRegion() =>
        RegionFromLocale(Environment.GetEnvironmentVariable("LC_ALL"))
        ?? RegionFromLocale(Environment.GetEnvironmentVariable("LC_ADDRESS"))
        ?? RegionFromLocale(Environment.GetEnvironmentVariable("LANG"))
        ?? RegionFromCulture(CultureInfo.CurrentCulture);

    /// <summary>Extracts the region from a POSIX locale such as en_GB.UTF-8 or de_DE@euro.</summary>
    public static string? RegionFromLocale(string? locale)
    {
        var name = locale?.Split('.', '@')[0];
        return name is not null && name.Contains('_', StringComparison.Ordinal) ? ResolveRegion(name) : null;
    }

    private static string? RegionFromCulture(CultureInfo culture)
    {
        if (string.IsNullOrEmpty(culture.Name))
        {
            return null;
        }

        try
        {
            return ResolveRegion(new RegionInfo(culture.Name).TwoLetterISORegionName);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static string BuildPhotonUrl(string query, string? region)
    {
        var url = $"https://photon.komoot.io/api/?limit={CandidateLimit}&lang=en&q={Uri.EscapeDataString(query)}";
        if (region is not null && CountryCentres.TryGetValue(region, out var centre))
        {
            url += string.Create(
                CultureInfo.InvariantCulture,
                $"&lat={centre.Latitude}&lon={centre.Longitude}&zoom={centre.Zoom}&location_bias_scale=0.2");
        }

        return url;
    }

    /// <summary>Stable-sorts results so those in <paramref name="region"/> come first, keeping the geocoder's order otherwise.</summary>
    public static IEnumerable<T> PreferRegion<T>(IEnumerable<T> results, Func<T, string?> countryCode, string? region) =>
        region is null
            ? results
            : results.OrderBy(item => StringComparer.OrdinalIgnoreCase.Equals(countryCode(item), region) ? 0 : 1);
}
