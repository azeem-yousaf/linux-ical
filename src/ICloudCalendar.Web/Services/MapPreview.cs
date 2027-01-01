using System.Globalization;

namespace ICloudCalendar.Web.Services;

/// <summary>Rules for the small map shown beside an event's address.</summary>
public static class MapPreview
{
    public const int MaximumZoom = 19;

    /// <summary>Joins the lines of a multi-line location (as Apple Calendar writes them) into one searchable address.</summary>
    public static string NormalizeLocation(string? location) =>
        string.Join(", ", (location ?? string.Empty)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.TrimEnd(',')));

    /// <summary>
    /// Whether a location reads like a postal address rather than a label such as "Studio" or "Zoom".
    /// Only address-like locations are geocoded, so that a room name never produces a misleading map.
    /// </summary>
    public static bool LooksLikeAddress(string? location)
    {
        var value = NormalizeLocation(location);
        if (value.Length is < 5 or > 300
            || value.Contains("://", StringComparison.Ordinal)
            || !value.Any(char.IsLetter))
        {
            return false;
        }

        return value.Contains(',', StringComparison.Ordinal) || value.Any(char.IsAsciiDigit);
    }

    /// <summary>Picks a zoom level that frames the kind of place the geocoder matched.</summary>
    public static int ZoomForPlaceType(string? placeType) => placeType?.ToLowerInvariant() switch
    {
        "house" => 16,
        "street" => 15,
        "locality" or "district" => 13,
        "city" => 11,
        "county" => 9,
        "state" => 6,
        "country" => 4,
        _ => 14
    };

    public static bool IsValidTile(int zoom, int x, int y)
    {
        if (zoom is < 0 or > MaximumZoom)
        {
            return false;
        }

        var tilesPerSide = 1 << zoom;
        return x >= 0 && x < tilesPerSide && y >= 0 && y < tilesPerSide;
    }

    public static string BuildTileUrl(int zoom, int x, int y) =>
        string.Create(CultureInfo.InvariantCulture, $"https://tile.openstreetmap.org/{zoom}/{x}/{y}.png");
}
