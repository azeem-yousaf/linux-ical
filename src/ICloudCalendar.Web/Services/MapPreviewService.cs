using System.Text.Json;
using ICloudCalendar.Web.Models;
using Microsoft.Extensions.Caching.Memory;

namespace ICloudCalendar.Web.Services;

/// <summary>
/// Looks up event addresses and fetches OpenStreetMap tiles on the browser's behalf, so the page
/// never contacts a third party directly. Results are cached to keep requests to the public services low.
/// </summary>
public sealed class MapPreviewService : IDisposable
{
    private const int MaximumTileBytes = 512 * 1024;
    private static readonly TimeSpan TileLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan PointLifetime = TimeSpan.FromDays(1);
    private static readonly object NoMatch = new();

    private readonly HttpClient _client = new() { Timeout = TimeSpan.FromSeconds(8) };
    private readonly MemoryCache _tiles = new(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });
    private readonly MemoryCache _points = new(new MemoryCacheOptions { SizeLimit = 2000 });

    public MapPreviewService()
    {
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("LinuxICloudCalendar/1.0 (https://github.com/azeem-yousaf/linux-ical)");
    }

    /// <summary>Finds the coordinates of an address-like location, or null when it has no confident match.</summary>
    public async Task<MapPoint?> LocateAsync(string? location, string? region, CancellationToken cancellationToken)
    {
        if (!MapPreview.LooksLikeAddress(location))
        {
            return null;
        }

        var address = MapPreview.NormalizeLocation(location);
        var key = address.ToUpperInvariant();
        if (_points.TryGetValue(key, out var cached))
        {
            return cached as MapPoint;
        }

        try
        {
            var searchRegion = LocationSearchBias.MachineRegion() ?? LocationSearchBias.ResolveRegion(region);
            using var response = await _client.GetAsync(LocationSearchBias.BuildPhotonUrl(address, searchRegion), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var point = LocationSearchBias.PreferRegion(
                    document.RootElement.GetProperty("features").EnumerateArray(),
                    feature => PropertyText(feature, "countrycode"),
                    searchRegion)
                .Select(ReadPoint)
                .FirstOrDefault(value => value is not null);
            _points.Set(key, (object?)point ?? NoMatch, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = PointLifetime });
            return point;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Returns the PNG for one map tile, or null when it cannot be fetched.</summary>
    public async Task<byte[]?> GetTileAsync(int zoom, int x, int y, CancellationToken cancellationToken)
    {
        if (!MapPreview.IsValidTile(zoom, x, y))
        {
            return null;
        }

        var key = (zoom, x, y);
        if (_tiles.TryGetValue(key, out byte[]? cached))
        {
            return cached;
        }

        try
        {
            using var response = await _client.GetAsync(MapPreview.BuildTileUrl(zoom, x, y), cancellationToken);
            if (!response.IsSuccessStatusCode
                || response.Content.Headers.ContentType?.MediaType != "image/png"
                || response.Content.Headers.ContentLength > MaximumTileBytes)
            {
                return null;
            }

            var tile = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            if (tile.Length is 0 or > MaximumTileBytes)
            {
                return null;
            }

            _tiles.Set(key, tile, new MemoryCacheEntryOptions { Size = tile.Length, AbsoluteExpirationRelativeToNow = TileLifetime });
            return tile;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _tiles.Dispose();
        _points.Dispose();
    }

    private static MapPoint? ReadPoint(JsonElement feature)
    {
        if (!feature.TryGetProperty("geometry", out var geometry)
            || !geometry.TryGetProperty("coordinates", out var coordinates)
            || coordinates.ValueKind != JsonValueKind.Array
            || coordinates.GetArrayLength() < 2
            || !coordinates[0].TryGetDouble(out var longitude)
            || !coordinates[1].TryGetDouble(out var latitude)
            || latitude is < -85 or > 85
            || longitude is < -180 or > 180)
        {
            return null;
        }

        return new MapPoint(latitude, longitude, MapPreview.ZoomForPlaceType(PropertyText(feature, "type")));
    }

    private static string? PropertyText(JsonElement feature, string name) =>
        feature.TryGetProperty("properties", out var properties)
        && properties.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
