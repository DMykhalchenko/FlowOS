// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using Xunit;

namespace FlowOS.Tests.Component;

// #13955 (D52-K36; boards SeekFormGeneral, SeekFormDistricts, SeekFormDistrictPicked): four districts in view, the rest behind «Інший район ›».
public sealed class SeekPlacesTests : FlowOSTestContext
{
    internal const string Table = """
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [], "districts": [
            { "slug": "tsentr", "nameUk": "Центр", "nameEn": "Tsentr", "locativeUk": "в центрі" },
            { "slug": "podil", "nameUk": "Поділ", "nameEn": "Podil", "locativeUk": "на Подолі", "alternateNames": ["Подол"] },
            { "slug": "pechersk", "nameUk": "Печерськ", "nameEn": "Pechersk", "locativeUk": "на Печерську" },
            { "slug": "obolon", "nameUk": "Оболонь", "nameEn": "Obolon", "locativeUk": "на Оболоні" },
            { "slug": "pozniaky", "nameUk": "Позняки", "nameEn": "Pozniaky", "locativeUk": "на Позняках" },
            { "slug": "troieshchyna", "nameUk": "Троєщина", "nameEn": "Troieshchyna", "locativeUk": "на Троєщині" } ] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] },
          { "slug": "odesa", "nameUk": "Одеса", "locativeUk": "в Одесі", "aliases": ["Одесса"], "districts": [
            { "slug": "arkadiia", "nameUk": "Аркадія", "nameEn": "Arkadiia", "locativeUk": "в Аркадії" } ] } ] }
        """;

    private static readonly ICityReference Cities = JsonCityReference.FromJson(Table);

    private static City CityOf(string slug) => Cities.All.Single(c => c.Slug == slug);

    private static string[] Slugs(IEnumerable<PlaceChoice> places) => [.. places.Select(p => p.Slug)];

    [Fact]
    public void TheBoardsFourDistrictsAreInView_InTheBoardsOrder() =>
        Assert.Equal(["podil", "pechersk", "obolon", "pozniaky"], Slugs(SeekPlaces.DistrictsInViewOf(CityOf("kyiv"), picked: null)));

    [Fact]
    public void ADistrictPickedFromTheList_StandsAsAFifth_AndOneInViewDoesNotRepeat()
    {
        Assert.Equal(["podil", "pechersk", "obolon", "pozniaky", "troieshchyna"], Slugs(SeekPlaces.DistrictsInViewOf(CityOf("kyiv"), "troieshchyna")));
        Assert.Equal(4, SeekPlaces.DistrictsInViewOf(CityOf("kyiv"), "obolon").Count);
        Assert.Equal(4, SeekPlaces.DistrictsInViewOf(CityOf("kyiv"), "atlantis").Count);
    }

    [Fact]
    public void ACityWithEveryDistrictInView_HasNothingBehindTheKey()
    {
        Assert.True(SeekPlaces.HasDistrictsOutOfView(CityOf("kyiv")));
        Assert.False(SeekPlaces.HasDistrictsOutOfView(CityOf("odesa")));
        Assert.Equal(["arkadiia"], Slugs(SeekPlaces.DistrictsInViewOf(CityOf("odesa"), picked: null)));
    }

    [Fact]
    public void TheListGoesByTheUkrainianAlphabet() =>
        Assert.Equal(["obolon", "pechersk", "podil", "pozniaky", "troieshchyna", "tsentr"], Slugs(SeekPlaces.AllDistricts(CityOf("kyiv"))));

    [Fact]
    public void ACityOutsideTheBoardsThree_JoinsThemOncePicked()
    {
        Assert.Equal(["kyiv", "lviv"], Slugs(SeekPlaces.CitiesInView(Cities, picked: null)));
        Assert.Equal(["kyiv", "lviv", "odesa"], Slugs(SeekPlaces.CitiesInView(Cities, "odesa")));
    }

    [Theory]
    [InlineData("под")]
    [InlineData("Podil")]
    [InlineData("под ")]
    public void TheField_NarrowsTheList_ByAnyNameOfThePlace(string typed)
    {
        var cut = Render<FlowPlaceSheet>(p => p.Add(x => x.Title, "Інший район").Add(x => x.Subtitle, "Київ").Add(x => x.SearchLabel, "Знайти район")
            .Add(x => x.Places, SeekPlaces.AllDistricts(CityOf("kyiv"))).Add(x => x.Selected, "podil"));
        Assert.Equal(6, cut.FindAll(".fps-row").Count);

        cut.Find(".fps-input").Input(typed);

        var row = Assert.Single(cut.FindAll(".fps-row"));
        Assert.Equal("Поділ", row.TextContent.Trim());
        Assert.Equal("true", row.GetAttribute("aria-checked"));
    }
}
