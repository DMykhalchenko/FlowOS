// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.AirAlarm;

public sealed class AlarmRegionsTests
{
    private static IReadOnlyList<string> CatalogueSlugs()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));
        return [.. document.RootElement.GetProperty("cities").EnumerateArray().Select(c => c.GetProperty("slug").GetString()!)];
    }

    [Fact]
    public void EveryCityOfTheCatalogue_HasARegion_AndEveryRegionBelongsToACity()
    {
        var slugs = CatalogueSlugs();

        Assert.NotEmpty(slugs);
        Assert.Equal(slugs.Order(), AlarmRegions.CitySlugs.Order());
    }

    [Fact]
    public void KyivCityIsAUnitOfItsOwn_31_NotKyivOblast_14()
    {
        var kyiv = AlarmRegions.OfCity("kyiv")!;

        Assert.Equal(["31"], kyiv.Uids);
        Assert.Equal("м. Київ", kyiv.Name);
        Assert.DoesNotContain("14", kyiv.Uids);
    }

    [Theory]
    [InlineData("lviv", "27")]
    [InlineData("kharkiv", "22")]
    [InlineData("odesa", "18")]
    [InlineData("dnipro", "9")]
    [InlineData("zaporizhzhia", "12")]
    [InlineData("vinnytsia", "4")]
    [InlineData("poltava", "19")]
    [InlineData("chernihiv", "25")]
    [InlineData("ivano-frankivsk", "13")]
    [InlineData("uzhhorod", "11")]
    [InlineData("chernivtsi", "26")]
    public void ACityIsReadAgainstItsOblastUid_AsTheProvidersPageListsIt(string slug, string uid)
    {
        Assert.Equal([uid], AlarmRegions.OfCity(slug)!.Uids);
    }

    [Fact]
    public void TheShortNameDropsTheCityPrefix_AndAnOblastKeepsItsName()
    {
        Assert.Equal("Київ", AlarmRegions.OfCity("kyiv")!.ShortName);
        Assert.Equal("Львівська область", AlarmRegions.OfCity("lviv")!.ShortName);
        Assert.All(AlarmRegions.CitySlugs.Select(s => AlarmRegions.OfCity(s)!), r => Assert.DoesNotContain("м. ", r.ShortName));
    }

    [Fact]
    public void ACityThatIsNotInTheTable_HasNoRegion()
    {
        Assert.Null(AlarmRegions.OfCity("mukachevo"));
        Assert.Null(AlarmRegions.OfCity(null));
    }

    [Fact]
    public void NoTwoCitiesShareAUidExceptByOblast_AndEveryUidIsAWholeNumber()
    {
        var all = AlarmRegions.CitySlugs.Select(s => AlarmRegions.OfCity(s)!).ToList();

        Assert.All(all.SelectMany(r => r.Uids), uid => Assert.True(int.TryParse(uid, out var n) && n > 0));
        Assert.Equal(all.Count, all.Select(r => r.Name).Distinct().Count());
    }
}
