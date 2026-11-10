// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Platform;
using BbTenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId;

namespace FlowOS.Tests.Component;

// #9976 layer 4f, baseline §4.7 — a class of a tenant the listing does not list, a confidential discipline, a discipline with no page group and an in-person class with no venue never appear on a page: not as a
// row, not in a count. The positive control (a listed tenant's class of an ordinary discipline) is in the SAME placement, so a builder that placed nothing would fail the «still there» half.
public sealed class ClassCatalogueListabilityTests
{
    private static readonly DateTimeOffset From = new(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Listed = Guid.NewGuid();
    private static readonly Guid NotListed = Guid.NewGuid();

    private static readonly Dictionary<Guid, ListablePlaceRef> Places = new() { [Listed] = new(new BbTenantId(Listed), "prostir", "Простір", null, "Київ") };

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }""");

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [ { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [ { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" } ] },
                          { "key": "psychological-support", "nameUk": "Підтримка", "nameEn": "Support", "families": [ { "key": "art-therapy", "nameUk": "Арт-терапія", "nameEn": "Art", "classesOfUk": "з арт-терапії" } ] } ],
          "disciplines": [ { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" },
                           { "name": "Art Therapy", "element": "Water", "nameUk": "Арт-терапія", "nameEn": "Art Therapy", "direction": "psychological-support", "family": "art-therapy" } ] }
        """);

    private sealed class Taxonomy : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element) { element = "Wood"; return true; }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() =>
            [new("Vinyasa", "Wood", "Vinyasa", false), new("Art Therapy", "Water", "Art Therapy", true)];
    }

    private static PublicSlotDto Slot(string discipline, Guid? tenant, string title, string format = "InPerson") =>
        new(Guid.NewGuid(), tenant, title, From.AddDays(1), From.AddDays(1).AddHours(1), 10, "Teacher", Guid.NewGuid(), discipline, null, 30_000, null, "Class", format);

    [Fact]
    public void OnlyTheClassOfAListedTenant_OfAnOrdinaryDisciplineWithAVenue_IsOnAPage()
    {
        var placement = ClassCatalogueSupplyBuilder.Place(From, From.AddDays(14),
        [
            Slot("Vinyasa", Listed, "the one that belongs"),
            Slot("Vinyasa", NotListed, "a tenant the listing does not list"),
            Slot("Art Therapy", Listed, "a confidential discipline"),
            Slot("Unheard Of", Listed, "a discipline with no page group"),
            Slot("Vinyasa", null, "an in-person class with no venue"),
        ], Places, Cities, Catalogue, new Taxonomy());

        var content = ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), placement.Classes);

        Assert.Equal(["the one that belongs"], content.Rows.Select(r => r.Title));
        Assert.Equal(1, placement.Supply.Pages.Single(p => p.City == "kyiv" && p.Group == "yoga").Classes);
        Assert.Equal(4, placement.Supply.NotPlaced);
        Assert.DoesNotContain(placement.Classes, c => c.Slot.Title.StartsWith("a ", StringComparison.Ordinal));
    }

    [Fact]
    public void ATeachersOwnOnlineClass_IsOnTheOnlinePage_AndOnNoCityPage()
    {
        var placement = ClassCatalogueSupplyBuilder.Place(From, From.AddDays(14), [Slot("Vinyasa", null, "online", "Online")], Places, Cities, Catalogue, new Taxonomy());

        Assert.Single(ClassCataloguePageContent.For(new ClassCatalogueTarget("online", "yoga"), placement.Classes).Rows);
        Assert.Empty(ClassCataloguePageContent.For(new ClassCatalogueTarget("kyiv", "yoga"), placement.Classes).Rows);
    }
}
