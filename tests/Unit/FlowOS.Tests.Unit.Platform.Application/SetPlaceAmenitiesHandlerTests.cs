// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class SetPlaceAmenitiesHandlerTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    private const string Document = """
        { "version": "v1",
          "disciplines": [ { "name": "Vinyasa", "element": "Wood" } ],
          "groups": [
            { "key": "safety", "kind": "Amenity", "nameUk": "Безпека", "nameEn": "Safety" },
            { "key": "comfort", "kind": "Amenity", "nameUk": "Зручності", "nameEn": "Comfort" } ],
          "entries": [
            { "key": "power.generator", "kind": "Amenity", "group": "safety", "nameUk": "Генератор", "nameEn": "Generator", "detail": "Hours" },
            { "key": "safety.shelter", "kind": "Amenity", "group": "safety", "nameUk": "Укриття", "nameEn": "Shelter", "detail": "Shelter" },
            { "key": "comfort.parking", "kind": "Amenity", "group": "comfort", "nameUk": "Парковка", "nameEn": "Parking", "detail": "Choice", "detailOptions": ["free", "paid"] },
            { "key": "comfort.shower", "kind": "Amenity", "group": "comfort", "nameUk": "Душ", "nameEn": "Shower" } ] }
        """;

    private static (SetPlaceAmenitiesHandler Handler, FakePlaceCharacteristicsRepository Repo) Create()
    {
        var repo = new FakePlaceCharacteristicsRepository();
        return (new SetPlaceAmenitiesHandler(repo, JsonCatalogueReader.FromJson(Document)), repo);
    }

    private static PlaceAmenityDto Plain(string key) => new(key, null, null, null, null, null, null, null);

    private static Task<PlaceAmenitiesDto> Set(SetPlaceAmenitiesHandler h, PlaceAmenityDto[] amenities, OwnAmenityDto[]? own = null) =>
        h.HandleAsync(new SetPlaceAmenitiesCommand(TenantId, amenities, own ?? [], "owner"), CancellationToken.None);

    [Fact]
    public async Task KnownAmenities_WithTheirDetails_AreStored()
    {
        var (handler, _) = Create();

        var result = await Set(handler,
        [
            new("power.generator", 6, null, null, null, null, null, null),
            new("safety.shelter", null, null, null, "підвал", 4, "PauseUntilAllClear", "ідемо в укриття, повертаємось після відбою"),
            new("comfort.parking", null, null, "free", null, null, null, null),
            Plain("comfort.shower"),
        ]);

        Assert.Equal(4, result.Amenities.Count);
        Assert.Equal(6, result.Amenities[0].Hours);
        Assert.Equal(4, result.Amenities[1].ShelterMinutes);
        Assert.Equal("PauseUntilAllClear", result.Amenities[1].ShelterOutcome);
        Assert.Equal("ідемо в укриття, повертаємось після відбою", result.Amenities[1].ShelterNote);
    }

    [Fact]
    public async Task Shelter_InsideTheBuilding_IsZeroMinutes_AndAnythingPast30IsRefused()
    {
        var (handler, _) = Create();

        var inside = await Set(handler, [new("safety.shelter", null, null, null, "підвал", 0, null, null)]);
        Assert.Equal(0, inside.Amenities.Single().ShelterMinutes);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Set(handler, [new("safety.shelter", null, null, null, "підвал", 31, null, null)]));
        Assert.Equal("place.amenity_shelter_minutes_invalid", ex.Message);
    }

    [Theory]
    [InlineData("Explode")]
    [InlineData("2")]
    [InlineData("99")]
    public async Task ShelterOutcome_MustBeANamedOutcome_ANumberOrUnknownNameIsRefused(string outcome)
    {
        var (handler, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Set(handler, [new("safety.shelter", null, null, null, "підвал", 3, outcome, null)]));
        Assert.Equal("place.amenity_shelter_outcome_invalid", ex.Message);
    }

    [Fact]
    public async Task ShelterNote_AllowsThreeHundredCharacters_NotThreeHundredAndOne()
    {
        var (handler, _) = Create();

        var ok = await Set(handler,
            [new("safety.shelter", null, null, null, "підвал", 3, "ContinueInShelter", new string('я', 300))]);
        Assert.Equal(300, ok.Amenities.Single().ShelterNote!.Length);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Set(handler, [new("safety.shelter", null, null, null, "підвал", 3, null, new string('я', 301))]));
        Assert.Equal("place.amenity_text_invalid", ex.Message);
    }

    [Fact]
    public async Task UnknownKey_IsRefused()
    {
        var (handler, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Set(handler, [Plain("power.nuclear")]));
        Assert.Equal("place.amenity_unknown", ex.Message);
    }

    [Fact]
    public async Task DisciplineKey_IsNotAnAmenity()
    {
        var (handler, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Set(handler, [Plain("Vinyasa")]));
        Assert.Equal("place.amenity_unknown", ex.Message);
    }

    [Theory]
    [InlineData("comfort.shower", 3)]
    public async Task DetailOnAnAmenityThatTakesNone_IsRefused(string key, int hours)
    {
        var (handler, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Set(handler, [new(key, hours, null, null, null, null, null, null)]));
        Assert.Equal("place.amenity_detail_mismatch", ex.Message);
    }

    [Fact]
    public async Task WrongKindOfDetail_IsRefused()
    {
        var (handler, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Set(handler, [new("power.generator", null, 3, null, null, null, null, null)]));
        Assert.Equal("place.amenity_detail_mismatch", ex.Message);
    }

    [Fact]
    public async Task ChoiceOutsideTheCataloguedOptions_IsRefused()
    {
        var (handler, _) = Create();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Set(handler, [new("comfort.parking", null, null, "valet", null, null, null, null)]));
        Assert.Equal("place.amenity_choice_unknown", ex.Message);
    }

    [Fact]
    public async Task OwnAmenity_WithAKnownGroupOrNone_IsStored_AnUnknownGroupIsRefused()
    {
        var (handler, _) = Create();

        var ok = await Set(handler, [], [new("Чайна кімната", "comfort"), new("Піаніно", null)]);
        Assert.Equal(2, ok.OwnAmenities.Count);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Set(handler, [], [new("X", "nope")]));
        Assert.Equal("place.own_amenity_group_unknown", ex.Message);
    }

    [Fact]
    public async Task ChoiceAndGroup_AreStoredInTheCataloguesOwnSpelling()
    {
        var (handler, _) = Create();

        var result = await Set(
            handler,
            [new("comfort.parking", null, null, "PAID", null, null, null, null)],
            [new("Чайна", "COMFORT")]);

        Assert.Equal("paid", result.Amenities.Single().Choice);
        Assert.Equal("comfort", result.OwnAmenities.Single().Group);
    }

    [Fact]
    public async Task GetPlaceAmenities_ForATenantThatNeverDeclaredAny_IsEmpty()
    {
        var repo = new FakePlaceCharacteristicsRepository();

        var result = await new GetPlaceAmenitiesHandler(repo)
            .HandleAsync(new GetPlaceAmenitiesQuery(TenantId), CancellationToken.None);

        Assert.Empty(result.Amenities);
        Assert.Empty(result.OwnAmenities);
    }
}
