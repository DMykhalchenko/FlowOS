// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class GetPlaceConditionsHandlerTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    private const string Document = """
        { "version": "v1",
          "disciplines": [ { "name": "Vinyasa", "element": "Wood" } ],
          "groups": [
            { "key": "safety", "kind": "Amenity", "nameUk": "Світло й безпека", "nameEn": "Light and safety" },
            { "key": "access", "kind": "Amenity", "nameUk": "Доступність", "nameEn": "Accessibility" },
            { "key": "comfort", "kind": "Amenity", "nameUk": "Зручності", "nameEn": "Comfort" } ],
          "entries": [
            { "key": "power.generator", "kind": "Amenity", "group": "safety", "nameUk": "Генератор", "nameEn": "Generator", "detail": "Hours", "pinned": 2 },
            { "key": "safety.shelter", "kind": "Amenity", "group": "safety", "nameUk": "Укриття", "nameEn": "Shelter", "detail": "Shelter", "pinned": 1 },
            { "key": "access.lift", "kind": "Amenity", "group": "access", "nameUk": "Ліфт", "nameEn": "Lift", "detail": "Floor" },
            { "key": "access.step_free", "kind": "Amenity", "group": "access", "nameUk": "Без сходинок", "nameEn": "Step-free" },
            { "key": "comfort.shower", "kind": "Amenity", "group": "comfort", "nameUk": "Душ", "nameEn": "Shower", "pinned": 3 },
            { "key": "comfort.lockers", "kind": "Amenity", "group": "comfort", "nameUk": "Шафки", "nameEn": "Lockers" } ] }
        """;

    private static async Task<GetPlaceConditionsHandler> Declared(
        PlaceAmenityDto[] amenities, OwnAmenityDto[]? own = null)
    {
        var repo = new FakePlaceCharacteristicsRepository();
        var catalogue = JsonCatalogueReader.FromJson(Document);
        await new SetPlaceAmenitiesHandler(repo, catalogue).HandleAsync(
            new SetPlaceAmenitiesCommand(TenantId, amenities, own ?? [], "owner"), CancellationToken.None);
        return new GetPlaceConditionsHandler(repo, catalogue);
    }

    private static PlaceAmenityDto Plain(string key) => new(key, null, null, null, null, null, null, null);

    private static Task<PlaceConditionsDto> Read(GetPlaceConditionsHandler h, string culture = "uk") =>
        h.HandleAsync(new GetPlaceConditionsQuery(TenantId, culture), CancellationToken.None);

    [Fact]
    public async Task NothingDeclared_IsEmpty()
    {
        var handler = new GetPlaceConditionsHandler(new FakePlaceCharacteristicsRepository(), JsonCatalogueReader.FromJson(Document));

        var result = await Read(handler);

        Assert.Empty(result.Groups);
        Assert.Empty(result.Badges);
        Assert.Equal(0, result.Total);
    }

    // D19-S3, #10444 — the line under the name travels with the conditions, in the order the host chose, and is empty when none is chosen.
    [Fact]
    public async Task TheLineUnderTheName_IsReadInTheOrderTheHostChose_AndIsEmptyWhenNoneIsChosen()
    {
        var repo = new FakePlaceCharacteristicsRepository();
        var catalogue = JsonCatalogueReader.FromJson(Document);
        await new SetPlaceAmenitiesHandler(repo, catalogue).HandleAsync(
            new SetPlaceAmenitiesCommand(TenantId, [Plain("comfort.shower"), Plain("power.generator")], [], "owner"), CancellationToken.None);
        var handler = new GetPlaceConditionsHandler(repo, catalogue);

        Assert.Empty((await Read(handler)).UnderNameKeys!);

        await new SetPlaceUnderNameLineHandler(repo, TimeProvider.System).HandleAsync(
            new SetPlaceUnderNameLineCommand(TenantId, ["power.generator", "comfort.shower"], "owner"), CancellationToken.None);

        Assert.Equal(["power.generator", "comfort.shower"], (await Read(handler)).UnderNameKeys);
    }

    [Fact]
    public async Task Groups_FollowTheCataloguesOrder_NamesFollowTheCulture()
    {
        var handler = await Declared([Plain("comfort.shower"), Plain("power.generator")]);

        var uk = await Read(handler, "uk");
        var en = await Read(handler, "en");

        Assert.Equal(["safety", "comfort"], uk.Groups.Select(g => g.Key));
        Assert.Equal(["Світло й безпека", "Зручності"], uk.Groups.Select(g => g.Name));
        Assert.Equal(["Light and safety", "Comfort"], en.Groups.Select(g => g.Name));
        Assert.Equal("Генератор", uk.Groups[0].Items.Single().Name);
        Assert.Equal("Generator", en.Groups[0].Items.Single().Name);
    }

    [Fact]
    public async Task Badges_ArePinnedFirst_ThenCatalogueOrder_AndOwnOnesAreNotBadges()
    {
        var handler = await Declared(
            [Plain("comfort.lockers"), Plain("comfort.shower"), Plain("access.step_free"), Plain("power.generator"),
             new PlaceAmenityDto("safety.shelter", null, null, null, "підвал", 0, null, null)],
            [new OwnAmenityDto("Чайна кімната", "comfort")]);

        var result = await Read(handler);

        Assert.Equal(
            ["safety.shelter", "power.generator", "comfort.shower", "access.step_free", "comfort.lockers"],
            result.Badges.Select(b => b.Key));
        Assert.Equal(5, result.Total);
        Assert.DoesNotContain(result.Badges, b => b.IsOwn);
        Assert.Contains(result.Groups.Single(g => g.Key == "comfort").Items, i => i.IsOwn && i.Name == "Чайна кімната");
    }

    [Fact]
    public async Task Missing_IsListedOnlyOnceSomethingOfAccessIsDeclared()
    {
        var withoutAccess = await Read(await Declared([Plain("power.generator")]));
        var withAccess = await Read(await Declared([Plain("access.step_free")]));

        Assert.DoesNotContain(withoutAccess.Groups, g => g.Key == "access");
        Assert.Equal(["Ліфт"], withAccess.Groups.Single(g => g.Key == "access").Missing);
    }

    [Fact]
    public async Task AnOwnAmenity_WithNoKnownGroup_IsDrawnInAnOwnGroupNotLost()
    {
        var handler = await Declared([], [new OwnAmenityDto("Кіт Барсик", null)]);

        var result = await Read(handler);

        var own = Assert.Single(result.Groups);
        Assert.Equal("own", own.Key);
        Assert.Equal("Кіт Барсик", own.Items.Single().Name);
        Assert.Empty(result.Badges);
    }

    [Fact]
    public async Task TheOwnersValuesTravelAsValues_ShelterInsideTheBuildingIsZero_AndTheRuleDefaults()
    {
        var handler = await Declared(
            [new PlaceAmenityDto("safety.shelter", null, null, null, "підвал", 0, null, null),
             new PlaceAmenityDto("access.lift", null, 3, null, null, null, null, null)]);

        var result = await Read(handler);

        var shelter = result.Badges.Single(b => b.Key == "safety.shelter");
        Assert.Equal("підвал", shelter.ShelterWhere);
        Assert.Equal(0, shelter.ShelterMinutes);
        Assert.Equal("PauseAndShelter", shelter.ShelterOutcome);
        Assert.Equal(45, shelter.ShelterTransferAfterMinutes);
        Assert.Equal(3, result.Badges.Single(b => b.Key == "access.lift").Floor);
    }

    // #8390 — the «Умови» sheet draws the threshold of «Пауза й укриття» and no other rule's: the control for the test above.
    [Fact]
    public async Task TheTransferThreshold_TravelsForPauseAndShelter_AndIsAbsentForTheOtherRules()
    {
        var pause = await Read(await Declared(
            [new PlaceAmenityDto("safety.shelter", null, null, null, "підвал", 2, "PauseAndShelter", null, 60)]));
        var noted = await Read(await Declared(
            [new PlaceAmenityDto("safety.shelter", null, null, null, "підвал", 2, "PauseAndShelter", "Йдемо в підвал", 60)]));
        var cancel = await Read(await Declared(
            [new PlaceAmenityDto("safety.shelter", null, null, null, "підвал", 2, "Cancel", null)]));

        Assert.Equal(60, pause.Badges.Single().ShelterTransferAfterMinutes);
        Assert.Equal("Йдемо в підвал", noted.Badges.Single().ShelterNote);
        Assert.Equal("Cancel", cancel.Badges.Single().ShelterOutcome);
        Assert.Null(cancel.Badges.Single().ShelterTransferAfterMinutes);
    }
}
