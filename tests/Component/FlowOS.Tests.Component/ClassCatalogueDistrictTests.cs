// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Localization;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using BbTenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId;

namespace FlowOS.Tests.Component;

// #10317 — a catalogue page per group and district (boards ClassCatalogueDistrict, DeskClassCatalogueDistrict): a class lands on the page of its space's district only while that
// district is on the list of the city its address names; the address /classes/{city}/{group}/{district} parses only for a district of that city, never for online; the page shows
// only the district's classes, and its words take the district's locative («Йога на Подолі»). Every refusal has its control beside it.
public sealed class ClassCatalogueDistrictTests : FlowOSTestContext
{
    private static readonly CultureInfo Uk = new("uk");
    private static readonly DateTimeOffset From = new(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = From.AddDays(14);

    private static readonly Guid PodilSpace = Guid.NewGuid();
    private static readonly Guid ObolonSpace = Guid.NewGuid();
    private static readonly Guid NoDistrictSpace = Guid.NewGuid();
    private static readonly Guid StaleDistrictSpace = Guid.NewGuid();

    private static readonly Dictionary<Guid, ListablePlaceRef> Places = new()
    {
        [PodilSpace] = new(new BbTenantId(PodilSpace), "syntez", "Синтез", "вул. Хорива, 3", "Київ", "podil"),
        [ObolonSpace] = new(new BbTenantId(ObolonSpace), "ruh", "Рух", "просп. Оболонський, 21", "Київ", "obolon"),
        [NoDistrictSpace] = new(new BbTenantId(NoDistrictSpace), "linia", "Лінія", "вул. Басейна, 7", "Київ"),
        // A district of another city: the space moved, its stored slug is not on Kyiv's list.
        [StaleDistrictSpace] = new(new BbTenantId(StaleDistrictSpace), "moved", "Moved", null, "Київ", "sykhiv"),
    };

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [],
            "districts": [
              { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" },
              { "slug": "obolon", "nameUk": "Оболонь", "locativeUk": "на Оболоні" } ] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [],
            "districts": [ { "slug": "sykhiv", "nameUk": "Сихів", "locativeUk": "на Сихові" } ] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [
            { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
                { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" } ] } ],
          "disciplines": [
            { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
        """);

    private sealed class Taxonomy : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element) { element = "Wood"; return true; }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [new("Vinyasa", "Wood", "Vinyasa", false)];
    }

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public ClassCatalogueDistrictTests() => CultureInfo.CurrentUICulture = Uk;

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private static PublicSlotDto Slot(Guid tenant, string format = "InPerson") =>
        new(Guid.NewGuid(), tenant, "Class", From.AddDays(1), From.AddDays(1).AddHours(1), 10, "Марія", Guid.NewGuid(), "Vinyasa", null, 30_000, null, "Class", format);

    private static ClassCataloguePlacement Place(params PublicSlotDto[] slots) =>
        ClassCatalogueSupplyBuilder.Place(From, To, slots, Places, Cities, Catalogue, new Taxonomy());

    [Fact]
    public void AClassLandsOnTheDistrictPageOfItsSpace_AndStillOnTheCityPage()
    {
        var supply = Place(Slot(PodilSpace), Slot(PodilSpace), Slot(ObolonSpace), Slot(NoDistrictSpace)).Supply;

        Assert.Equal(4, supply.Pages.Single(p => p.City == "kyiv" && p.Group == "yoga" && p.District is null).Classes);
        Assert.Equal(2, supply.Pages.Single(p => p.District == "podil").Classes);
        Assert.Equal(1, supply.Pages.Single(p => p.District == "obolon").Classes);
        Assert.All(supply.Pages.Where(p => p.District is not null), p => Assert.Equal("yoga", p.Group));
    }

    [Fact]
    public void ADistrictNotOnTheCitysList_OrAnOnlineClass_MakesNoDistrictPage()
    {
        var supply = Place(Slot(StaleDistrictSpace), Slot(PodilSpace, format: "Online")).Supply;

        Assert.DoesNotContain(supply.Pages, p => p.District is not null);
        Assert.Contains(supply.Pages, p => p.City == "kyiv" && p.Group == "yoga");
    }

    [Fact]
    public void ThePlacedClassCarriesItsDistrict()
    {
        var placed = Place(Slot(PodilSpace), Slot(NoDistrictSpace)).Classes;

        Assert.Single(placed, p => p.District == "podil");
        Assert.Single(placed, p => p.District is null);
    }

    [Theory]
    [InlineData("kyiv", "yoga", "podil", "/classes/kyiv/yoga/podil")]
    [InlineData("Kyiv", "Yoga", "Podil", "/classes/kyiv/yoga/podil")]
    public void ADistrictOfTheCity_IsATarget_WithItsLowerCasePath(string city, string group, string district, string path) =>
        Assert.Equal(path, ClassCatalogueTarget.TryParse(city, group, district, Cities, Catalogue)!.Path);

    [Theory]
    [InlineData("kyiv", "yoga", "sykhiv")]
    [InlineData("kyiv", "yoga", "nowhere")]
    [InlineData("online", "yoga", "podil")]
    [InlineData("kyiv", "dance", "podil")]
    public void ADistrictOfAnotherCity_AnUnknownOne_OnlineOrAnUnknownGroup_IsNoTarget(string city, string group, string district) =>
        Assert.Null(ClassCatalogueTarget.TryParse(city, group, district, Cities, Catalogue));

    [Fact]
    public void WithoutADistrict_TheTargetIsTheGroupPage()
    {
        var target = ClassCatalogueTarget.TryParse("kyiv", "yoga", null, Cities, Catalogue)!;

        Assert.Null(target.District);
        Assert.Equal("/classes/kyiv/yoga", target.Path);
        Assert.Equal(target, new ClassCatalogueTarget("kyiv", "yoga", "podil").WithoutDistrict);
    }

    [Fact]
    public void TheDistrictPage_ListsOnlyTheDistrictsClasses()
    {
        var placed = Place(Slot(PodilSpace), Slot(PodilSpace), Slot(ObolonSpace), Slot(NoDistrictSpace)).Classes;

        var district = ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga", "podil"), placed);
        var group = ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), placed);

        Assert.Equal(2, district.Rows.Count);
        Assert.All(district.Rows, r => Assert.Equal("syntez", r.SpaceSlug));
        Assert.Equal(4, group.Rows.Count);
    }

    [Fact]
    public void TheWordsOfADistrictPage_TakeTheDistrictsLocative()
    {
        var text = new ClassCatalogueText(Services.GetRequiredService<IStringLocalizer<PublicResource>>(), Uk, Cities, Catalogue);
        var target = new ClassCatalogueTarget("kyiv", "yoga", "podil");
        var placed = Place(Slot(PodilSpace), Slot(PodilSpace)).Classes;

        Assert.Equal("Йога на Подолі", text.Heading(target));
        Assert.Equal("Йога у Києві", text.Heading(target.WithoutDistrict));
        Assert.StartsWith("Йога на Подолі", text.Title(target, 2));
        Assert.StartsWith("2 заняття з йоги на Подолі", text.Opening(ClassCataloguePageContent.For(target, placed), From, utc => utc));
        Assert.Equal("Поділ", text.DistrictName("kyiv", "podil"));
    }

    [Fact]
    public void TheDistrictBreadcrumbs_PassThroughTheGroupPage()
    {
        var text = new ClassCatalogueText(Services.GetRequiredService<IStringLocalizer<PublicResource>>(), Uk, Cities, Catalogue);

        var json = System.Text.Json.JsonDocument.Parse(ClassCatalogueJsonLd.Breadcrumbs(new ClassCatalogueTarget("kyiv", "yoga", "podil"), "https://flowos.in.ua", text, Cities, "Заняття", "Каталог"));
        var items = json.RootElement.GetProperty("itemListElement").EnumerateArray().ToList();

        Assert.Equal(["Каталог", "Київ", "Йога", "Поділ"], items.Select(i => i.GetProperty("name").GetString()!));
        Assert.Equal("https://flowos.in.ua/classes/kyiv/yoga", items[2].GetProperty("item").GetString());
        Assert.Equal("https://flowos.in.ua/classes/kyiv/yoga/podil", items[3].GetProperty("item").GetString());
    }
}
