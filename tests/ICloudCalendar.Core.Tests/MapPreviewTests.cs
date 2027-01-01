using ICloudCalendar.Web.Services;
using Shouldly;
using Xunit;

namespace ICloudCalendar.Core.Tests;

public sealed class MapPreviewTests
{
    [Theory]
    [InlineData("Tesco Express, 89 Bath Road, Bristol", true)]
    [InlineData("10 Downing Street", true)]
    [InlineData("Apple Park\nOne Apple Park Way, Cupertino", true)]
    [InlineData("Studio", false)]
    [InlineData("Zoom", false)]
    [InlineData("https://meet.example.com/room-42, online", false)]
    [InlineData("12345", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void LooksLikeAddressOnlyAcceptsLocationsThatReadLikePostalAddresses(string? location, bool expected)
    {
        MapPreview.LooksLikeAddress(location).ShouldBe(expected);
    }

    [Fact]
    public void NormalizeLocationJoinsTheLinesAppleCalendarWrites()
    {
        MapPreview.NormalizeLocation("Apple Park,\r\nOne Apple Park Way\n Cupertino ").ShouldBe("Apple Park, One Apple Park Way, Cupertino");
    }

    [Theory]
    [InlineData(0, 0, 0, true)]
    [InlineData(15, 32767, 32767, true)]
    [InlineData(15, 32768, 0, false)]
    [InlineData(15, 0, -1, false)]
    [InlineData(20, 0, 0, false)]
    [InlineData(-1, 0, 0, false)]
    public void IsValidTileRejectsTilesOutsideTheMap(int zoom, int x, int y, bool expected)
    {
        MapPreview.IsValidTile(zoom, x, y).ShouldBe(expected);
    }

    [Fact]
    public void ZoomForPlaceTypeFramesBuildingsCloserThanCities()
    {
        MapPreview.ZoomForPlaceType("house").ShouldBeGreaterThan(MapPreview.ZoomForPlaceType("city"));
        MapPreview.ZoomForPlaceType(null).ShouldBe(14);
    }

    [Fact]
    public void BuildTileUrlTargetsOpenStreetMap()
    {
        MapPreview.BuildTileUrl(15, 16200, 10900).ShouldBe("https://tile.openstreetmap.org/15/16200/10900.png");
    }
}
