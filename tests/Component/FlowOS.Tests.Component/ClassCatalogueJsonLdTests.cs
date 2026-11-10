// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #9976 layer 4e (with #9977) — the structured data of a catalogue page describes what the page shows, in the context of each class's own space, and carries nothing about a person: no performer, no booker.
public sealed class ClassCatalogueJsonLdTests : FlowOSTestContext
{
    private const string Origin = "https://flowos.test";

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [ { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
              { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" } ] } ],
          "disciplines": [ { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
        """);

    private static readonly DateTimeOffset Start = new(2026, 11, 11, 16, 0, 0, TimeSpan.Zero);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public ClassCatalogueJsonLdTests() => CultureInfo.CurrentUICulture = new CultureInfo("uk");

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private ClassCatalogueText Text() => new(Services.GetRequiredService<IStringLocalizer<PublicResource>>(), new CultureInfo("uk"), Cities, Catalogue);

    private static ClassCatalogueRow Row(int n, int? free = 5, string? space = "prostir", string? teacher = "Марія Бондар", bool online = false) =>
        new(Guid.NewGuid(), Start.AddHours(n), Start.AddHours(n + 1), "Вечірня віньяса " + n, "yoga", teacher, space, space is null ? null : "Простір Дихання", "вул. Сагайдачного, 12", 35_000, online, "Vinyasa", free);

    private static ClassCataloguePageContent Page(params ClassCatalogueRow[] rows) => new(new ClassCatalogueTarget("kyiv", "yoga"), rows, 3, 1, 35_000);

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void TheBreadcrumbs_MirrorTheVisibleOnes_CatalogueCityGroup()
    {
        var json = Parse(ClassCatalogueJsonLd.Breadcrumbs(new ClassCatalogueTarget("kyiv", "yoga"), Origin, Text(), Cities, "Заняття", "Каталог"));

        var items = json.GetProperty("itemListElement").EnumerateArray().ToList();
        Assert.Equal("BreadcrumbList", json.GetProperty("@type").GetString());
        Assert.Equal(["Каталог", "Київ", "Йога"], items.Select(i => i.GetProperty("name").GetString()));
        Assert.Equal([Origin + "/practitioners", Origin + "/classes/kyiv", Origin + "/classes/kyiv/yoga"], items.Select(i => i.GetProperty("item").GetString()));
    }

    [Fact]
    public void TheEvents_AreOnePerShownClass_EachBookedOnItsOwnSpacesPage_InThatSpacesContext()
    {
        var page = Page(Row(0), Row(1));

        var json = Parse(ClassCatalogueJsonLd.Events(page, 60, Origin, Cities)!);

        var events = json.GetProperty("itemListElement").EnumerateArray().Select(i => i.GetProperty("item")).ToList();
        Assert.Equal(2, events.Count);
        Assert.Equal($"{Origin}/s/prostir/book/{page.Rows[0].SlotId}", events[0].GetProperty("url").GetString());
        Assert.Equal("Вечірня віньяса 0", events[0].GetProperty("name").GetString());
        Assert.Equal("Простір Дихання", events[0].GetProperty("location").GetProperty("name").GetString());
    }

    [Fact]
    public void TheEvents_NameNoPerformerAndNoBooker()
    {
        var raw = ClassCatalogueJsonLd.Events(Page(Row(0, teacher: "Марія Бондар")), 60, Origin, Cities)!;

        Assert.DoesNotContain("performer", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("Марія Бондар", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("attendee", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void AClassWithNoSpace_IsLeftOutOfTheMarkup_AndOnlyThatClass()
    {
        var page = Page(Row(0), Row(1, space: null, online: true));

        var json = Parse(ClassCatalogueJsonLd.Events(page, 60, Origin, Cities)!);

        Assert.Single(json.GetProperty("itemListElement").EnumerateArray());
    }

    [Fact]
    public void AClassWithOnlyNoSpace_GivesNoList()
    {
        Assert.Null(ClassCatalogueJsonLd.Events(Page(Row(0, space: null, online: true)), 60, Origin, Cities));
    }

    [Theory]
    [InlineData(4, "https://schema.org/InStock")]
    [InlineData(0, "https://schema.org/SoldOut")]
    [InlineData(null, "https://schema.org/InStock")]
    public void TheOffer_SaysInStockFromTheFreeSeats_AndAClassWithNoCapacityIsAvailable(int? free, string availability)
    {
        var json = Parse(ClassCatalogueJsonLd.Events(Page(Row(0, free)), 60, Origin, Cities)!);

        var offer = json.GetProperty("itemListElement")[0].GetProperty("item").GetProperty("offers");
        Assert.Equal(availability, offer.GetProperty("availability").GetString());
    }

    [Fact]
    public void TheList_NamesOnlyTheClassesThePageShows_AtMostThirty()
    {
        var page = Page([.. Enumerable.Range(0, 45).Select(i => Row(i))]);

        Assert.Equal(30, Parse(ClassCatalogueJsonLd.Events(page, 60, Origin, Cities)!).GetProperty("itemListElement").GetArrayLength());
        Assert.Equal(3, Parse(ClassCatalogueJsonLd.Events(page, 3, Origin, Cities)!).GetProperty("itemListElement").GetArrayLength());
    }

    [Fact]
    public void TheRootPage_HasBreadcrumbsAlone()
    {
        Assert.Null(ClassCatalogueJsonLd.Events(new ClassCataloguePageContent(new ClassCatalogueTarget(null, null), [], 0, 0, null), 60, Origin, Cities));
    }
}
