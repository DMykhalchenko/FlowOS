// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Platform;
using BbTenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId;

namespace FlowOS.Tests.Component;

// #9976 — the supply of the class catalogue: which page each class lands on and what it does not place (visibility baseline §4.2, §4.3).
// Pure: the slots, the places, the city list and the taxonomy are values, so every refusal is asserted with its control beside it.
public sealed class ClassCatalogueSupplyBuilderTests
{
    private static readonly DateTimeOffset From = new(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = From.AddDays(14);

    private static readonly Guid KyivTenant = Guid.NewGuid();
    private static readonly Guid LvivTenant = Guid.NewGuid();
    private static readonly Guid VillageTenant = Guid.NewGuid();

    private static readonly Dictionary<Guid, ListablePlaceRef> Places = new()
    {
        [KyivTenant] = new(new BbTenantId(KyivTenant), "kyiv-studio", "Kyiv studio", "вул. Сагайдачного, 12", "м. Київ"),
        [LvivTenant] = new(new BbTenantId(LvivTenant), "lviv-studio", "Lviv studio", null, "Львів"),
        [VillageTenant] = new(new BbTenantId(VillageTenant), "village", "Village", null, "Бровари"),
    };

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": ["Kyiv"] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [
            { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
                { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" },
                { "key": "dance", "nameUk": "Танець", "nameEn": "Dance", "classesOfUk": "з танців" } ] },
            { "key": "psychological-support", "nameUk": "Підтримка", "nameEn": "Support", "families": [
                { "key": "art-therapy", "nameUk": "Арт-терапія", "nameEn": "Art Therapy", "classesOfUk": "з арт-терапії" } ] } ],
          "disciplines": [
            { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" },
            { "name": "Hatha", "element": "Earth", "nameUk": "Хатха", "nameEn": "Hatha", "direction": "movement-body", "family": "yoga" },
            { "name": "Salsa", "element": "Fire", "nameUk": "Сальса", "nameEn": "Salsa", "direction": "movement-body", "family": "dance" },
            { "name": "Art Therapy", "element": "Water", "nameUk": "Арт-терапія", "nameEn": "Art Therapy", "direction": "psychological-support", "family": "art-therapy" } ] }
        """);

    private sealed class Taxonomy(params string[] confidential) : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element) { element = "Wood"; return true; }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() =>
            [.. new[] { "Vinyasa", "Hatha", "Salsa", "Art Therapy" }.Select(n => new DisciplineTaxonomyEntry(n, "Wood", n, confidential.Contains(n)))];
    }

    private static PublicSlotDto Slot(
        string? discipline = "Vinyasa", Guid? tenant = null, string format = "InPerson", Guid? teacher = null, Guid? owner = null, string? teacherName = null) =>
        new(Guid.NewGuid(), tenant, "Class", From.AddDays(1), From.AddDays(1).AddHours(1), 10, teacherName, teacher, discipline, null, 30_000, owner, "Class", format);

    private static ClassCatalogueSupply Build(IEnumerable<PublicSlotDto> slots, params string[] confidential) =>
        ClassCatalogueSupplyBuilder.Build(From, To, [.. slots], Places, Cities, Catalogue, new Taxonomy(confidential));

    private static ClassCataloguePage Page(ClassCatalogueSupply s, string city, string? group) =>
        s.Pages.Single(p => p.City == city && p.Group == group);

    [Fact]
    public void ClassesAreCounted_PerCityAndPerGroup_AndTheCityPageIsTheirTotal()
    {
        var teacherA = Guid.NewGuid();
        var teacherB = Guid.NewGuid();

        var supply = Build([
            Slot("Vinyasa", KyivTenant, teacher: teacherA), Slot("Hatha", KyivTenant, teacher: teacherA), Slot("Hatha", KyivTenant, teacher: teacherB),
            Slot("Salsa", KyivTenant, teacher: teacherB), Slot("Vinyasa", LvivTenant, teacher: teacherA),
        ]);

        Assert.Equal(new ClassCataloguePage("kyiv", null, 4, 2), Page(supply, "kyiv", null));
        Assert.Equal(new ClassCataloguePage("kyiv", "yoga", 3, 2), Page(supply, "kyiv", "yoga"));
        Assert.Equal(new ClassCataloguePage("kyiv", "dance", 1, 1), Page(supply, "kyiv", "dance"));
        Assert.Equal(new ClassCataloguePage("lviv", "yoga", 1, 1), Page(supply, "lviv", "yoga"));
        Assert.Equal(0, supply.NotPlaced);
    }

    [Fact]
    public void ADisciplineWithNoPageGroup_AConfidentialOne_AndOneWithNoDiscipline_AreNotPlaced_EachForItsOwnReason()
    {
        var supply = Build([
            Slot("Vinyasa", KyivTenant),
            Slot("Art Therapy", KyivTenant),
            Slot("Unheard Of", KyivTenant),
            Slot(null, KyivTenant),
            Slot("  ", KyivTenant),
        ], confidential: "Art Therapy");

        Assert.Equal(1, Page(supply, "kyiv", "yoga").Classes);
        Assert.Equal(4, supply.NotPlaced);
        Assert.Equal(1, supply.NotPlacedByReason[ClassCatalogueSupplyBuilder.Reasons.Confidential]);
        Assert.Equal(1, supply.NotPlacedByReason[ClassCatalogueSupplyBuilder.Reasons.NoPageGroup]);
        Assert.Equal(2, supply.NotPlacedByReason[ClassCatalogueSupplyBuilder.Reasons.NoDiscipline]);
        Assert.DoesNotContain(supply.Pages, p => p.Group == "art-therapy");
    }

    // D52-X10b (#7673) — a class of a confidential discipline that the host stamped confidential (its leader owns the data) is listed, and counted like any other: the row then carries the bit, never a number (Q3).
    // The one that was not stamped — a space's own class, or any class while the release flag is off, when nothing is stamped — stays out, as before.
    [Fact]
    public void AConfidentialDisciplineClass_IsListedWhenStamped_AndLeftOutWhenNot()
    {
        var stamped = Slot("Vinyasa", KyivTenant) with { Confidential = true };
        var notStamped = Slot("Vinyasa", KyivTenant);

        var supply = Build([stamped, notStamped], confidential: "Vinyasa");

        Assert.Equal(1, Page(supply, "kyiv", "yoga").Classes);
        Assert.Equal(1, supply.NotPlacedByReason[ClassCatalogueSupplyBuilder.Reasons.Confidential]);
    }

    [Fact]
    public void ATenantTheListingDoesNotList_IsNotPlaced()
    {
        var supply = Build([Slot("Vinyasa", KyivTenant), Slot("Vinyasa", Guid.NewGuid())]);

        Assert.Equal(1, Page(supply, "kyiv", "yoga").Classes);
        Assert.Equal(1, supply.NotPlacedByReason[ClassCatalogueSupplyBuilder.Reasons.TenantNotListable]);
    }

    [Fact]
    public void ALocalityWithNoCity_IsNotPlaced_AndIsNamedOnce_NeverTransliterated()
    {
        var supply = Build([Slot("Vinyasa", VillageTenant), Slot("Hatha", VillageTenant), Slot("Vinyasa", KyivTenant)]);

        Assert.Equal(2, supply.NotPlacedByReason[ClassCatalogueSupplyBuilder.Reasons.NoCity]);
        Assert.Equal(["Бровари"], supply.UnknownLocalities);
        Assert.DoesNotContain(supply.Pages, p => p.City == "brovary");
    }

    [Fact]
    public void AnOnlineClass_IsOnTheOnlineGroupPage_WhateverTheCityOfItsSpace_AndAVenuelessTeacherBelongsThere()
    {
        var independent = Guid.NewGuid();

        var supply = Build([
            Slot("Vinyasa", KyivTenant, format: "Online"),
            Slot("Hatha", LvivTenant, format: "Online"),
            Slot("Vinyasa", null, format: "Online", owner: independent),
        ]);

        var online = Page(supply, "online", "yoga");
        Assert.Equal(3, online.Classes);
        Assert.Equal(1, online.Teachers);
        Assert.DoesNotContain(supply.Pages, p => p.City == "online" && p.Group is null);
        Assert.DoesNotContain(supply.Pages, p => p.City is "kyiv" or "lviv");
    }

    [Fact]
    public void AnInPersonClassWithNoVenue_IsNotPlaced_ItsCityCannotBeResolvedWithoutGuessing()
    {
        var supply = Build([Slot("Vinyasa", null, format: "InPerson", owner: Guid.NewGuid())]);

        Assert.Empty(supply.Pages);
        Assert.Equal(1, supply.NotPlacedByReason[ClassCatalogueSupplyBuilder.Reasons.VenuelessInPerson]);
    }

    [Fact]
    public void ATeacherIsKnownByActor_ElseByRosterName_AndAClassWithNeitherAddsNoTeacher()
    {
        var actor = Guid.NewGuid();

        var supply = Build([
            Slot("Vinyasa", KyivTenant, teacher: actor),
            Slot("Vinyasa", KyivTenant, teacher: actor),
            Slot("Vinyasa", KyivTenant, teacherName: " Олена "),
            Slot("Vinyasa", KyivTenant, teacherName: "олена"),
            Slot("Vinyasa", KyivTenant),
        ]);

        var yoga = Page(supply, "kyiv", "yoga");
        Assert.Equal(5, yoga.Classes);
        Assert.Equal(2, yoga.Teachers);
    }

    [Fact]
    public void TheSupplyCarriesCountsOnly_NoClassTeacherOrSpaceIsNamedInIt()
    {
        var supply = Build([Slot("Vinyasa", KyivTenant, teacher: Guid.NewGuid(), teacherName: "Олена Коваль")]);

        var text = System.Text.Json.JsonSerializer.Serialize(supply);

        Assert.DoesNotContain("Олена", text);
        Assert.DoesNotContain("Kyiv studio", text);
        Assert.DoesNotContain("Сагайдачного", text);
    }

    // #9976 layer 4 — the rows of a page are the classes its counts were made from, so a page cannot list a class its own number leaves out.
    [Fact]
    public void Place_KeepsTheClassesBehindTheCounts_WithTheirCityGroupAndPlace()
    {
        var slots = new[] { Slot("Vinyasa", KyivTenant), Slot("Salsa", KyivTenant), Slot("Vinyasa", LvivTenant), Slot("Unheard Of", KyivTenant) };

        var placement = ClassCatalogueSupplyBuilder.Place(From, To, slots, Places, Cities, Catalogue, new Taxonomy());

        Assert.Equal(3, placement.Classes.Count);
        Assert.Equal(placement.Supply.ClassesConsidered - placement.Supply.NotPlaced, placement.Classes.Count);
        var kyivYoga = Assert.Single(placement.Classes, c => c.City == "kyiv" && c.Group == "yoga");
        Assert.Equal("kyiv-studio", kyivYoga.Place!.Slug);
        Assert.Equal(Page(placement.Supply, "kyiv", "yoga").Classes, placement.Classes.Count(c => c.City == "kyiv" && c.Group == "yoga"));
    }

    [Fact]
    public void Place_AnOnlineClassOfATeacherWithNoSpace_HasNoPlace()
    {
        var online = Slot("Vinyasa", null, "Online", teacher: Guid.NewGuid());

        var placement = ClassCatalogueSupplyBuilder.Place(From, To, [online], Places, Cities, Catalogue, new Taxonomy());

        var placed = Assert.Single(placement.Classes);
        Assert.Equal("online", placed.City);
        Assert.Null(placed.Place);
    }
}

public sealed class ClassCatalogueThresholdsTests
{
    [Theory]
    [InlineData(0, 0, ClassCataloguePageState.Absent)]
    [InlineData(0, 5, ClassCataloguePageState.Absent)]
    [InlineData(1, 1, ClassCataloguePageState.Thin)]
    [InlineData(9, 9, ClassCataloguePageState.Thin)]
    [InlineData(10, 2, ClassCataloguePageState.Thin)]
    [InlineData(9, 3, ClassCataloguePageState.Thin)]
    [InlineData(10, 3, ClassCataloguePageState.Indexable)]
    [InlineData(40, 8, ClassCataloguePageState.Indexable)]
    public void APageIsAbsent_Thin_OrIndexable_ByTheLineOfTenClassesAndThreeTeachers(int classes, int teachers, ClassCataloguePageState expected) =>
        Assert.Equal(expected, ClassCatalogueThresholds.Evaluate(classes, teachers));

    [Theory]
    [InlineData(5, 2, ClassCataloguePageState.Indexable)]
    [InlineData(7, 3, ClassCataloguePageState.Indexable)]
    [InlineData(4, 3, ClassCataloguePageState.Thin)]
    [InlineData(5, 1, ClassCataloguePageState.Thin)]
    [InlineData(0, 3, ClassCataloguePageState.Absent)]
    public void APageThatWasIndexable_KeepsItUntilItFallsBelowHalfTheLine(int classes, int teachers, ClassCataloguePageState expected) =>
        Assert.Equal(expected, ClassCatalogueThresholds.Evaluate(classes, teachers, wasIndexable: true));

    [Fact]
    public void TheHalfLine_IsHalfOfTheLine()
    {
        Assert.Equal(ClassCatalogueThresholds.IndexableClasses / 2, ClassCatalogueThresholds.KeepClasses);
        Assert.Equal(5, ClassCatalogueThresholds.KeepClasses);
        Assert.Equal(2, ClassCatalogueThresholds.KeepTeachers);
    }

    [Fact]
    public void AQuietWeekAboveTheHalfLine_DoesNotFlipAnIndexablePage_ButSeedsNoNewOne()
    {
        Assert.Equal(ClassCataloguePageState.Thin, ClassCatalogueThresholds.Evaluate(6, 2));
        Assert.Equal(ClassCataloguePageState.Indexable, ClassCatalogueThresholds.Evaluate(6, 2, wasIndexable: true));
    }

}
