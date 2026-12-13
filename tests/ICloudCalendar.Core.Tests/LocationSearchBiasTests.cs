using ICloudCalendar.Web.Services;
using Shouldly;
using Xunit;

namespace ICloudCalendar.Core.Tests;

public sealed class LocationSearchBiasTests
{
    [Theory]
    [InlineData("en-GB", "GB")]
    [InlineData("en_gb", "GB")]
    [InlineData("GB", "GB")]
    [InlineData("zh-Hant-TW", "TW")]
    [InlineData("en", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("e1-G1", null)]
    public void ResolveRegionReadsTheRegionFromALanguageTag(string? requested, string? expected) =>
        LocationSearchBias.ResolveRegion(requested).ShouldBe(expected);

    [Theory]
    [InlineData("en_GB.UTF-8", "GB")]
    [InlineData("de_DE@euro", "DE")]
    [InlineData("C.UTF-8", null)]
    [InlineData("POSIX", null)]
    [InlineData(null, null)]
    public void RegionFromLocaleReadsPosixLocales(string? locale, string? expected) =>
        LocationSearchBias.RegionFromLocale(locale).ShouldBe(expected);

    [Fact]
    public void BuildPhotonUrlBiasesUnitedKingdomSearchesTowardTheUnitedKingdom()
    {
        var url = LocationSearchBias.BuildPhotonUrl("45 Victoria St", "GB");

        url.ShouldStartWith("https://photon.komoot.io/api/?");
        url.ShouldContain("q=45%20Victoria%20St");
        url.ShouldContain("lat=54&lon=-2.5");
        url.ShouldContain($"limit={LocationSearchBias.CandidateLimit}");
    }

    [Fact]
    public void BuildPhotonUrlSearchesWorldwideWhenTheRegionIsUnknown()
    {
        LocationSearchBias.BuildPhotonUrl("Station Road", null).ShouldNotContain("lat=");
        LocationSearchBias.BuildPhotonUrl("Station Road", "ZZ").ShouldNotContain("lat=");
    }

    [Fact]
    public void PreferRegionListsLocalResultsFirstAndKeepsForeignOnes()
    {
        var results = new[] { ("Melbourne", "AU"), ("Newcastle", "GB"), ("Valletta", "MT"), ("Kettering", "gb") };

        var ordered = LocationSearchBias.PreferRegion(results, item => item.Item2, "GB").Select(item => item.Item1);

        ordered.ShouldBe(["Newcastle", "Kettering", "Melbourne", "Valletta"]);
    }
}
