// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class PlaceNearbyTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void ADistance_IsAValidRow()
    {
        var metro = PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 400);

        Assert.Equal(400, metro.Metres);
        Assert.Null(metro.Place);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(20_001)]
    public void ADistanceOutOfBounds_IsRefused(int metres)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PlaceNearby.AtDistance(PlaceNearbyKind.Metro, metres));

        Assert.Equal("place.nearby_metres_invalid", ex.Message);
    }

    [Fact]
    public void TheBounds_AreInclusive()
    {
        Assert.Equal(1, PlaceNearby.AtDistance(PlaceNearbyKind.Metro, PlaceNearby.MinMetres).Metres);
        Assert.Equal(20_000, PlaceNearby.AtDistance(PlaceNearbyKind.Metro, PlaceNearby.MaxMetres).Metres);
    }

    [Fact]
    public void BothOrNeither_IsRefused_WithTheirOwnCodes()
    {
        Assert.Equal("place.nearby_distance_ambiguous",
            Assert.Throws<InvalidOperationException>(() => PlaceNearby.Build(PlaceNearbyKind.Metro, 400, PlaceNearbyPlace.InYard)).Message);
        Assert.Equal("place.nearby_distance_required",
            Assert.Throws<InvalidOperationException>(() => PlaceNearby.Build(PlaceNearbyKind.Metro, null, null)).Message);
    }

    [Fact]
    public void AnUnknownKindOrPlace_IsRefused()
    {
        Assert.Equal("place.nearby_kind_invalid",
            Assert.Throws<InvalidOperationException>(() => PlaceNearby.AtDistance((PlaceNearbyKind)99, 10)).Message);
        Assert.Equal("place.nearby_place_invalid",
            Assert.Throws<InvalidOperationException>(() => PlaceNearby.Build(PlaceNearbyKind.Metro, null, (PlaceNearbyPlace)99)).Message);
    }

    // The shelter that took a place word is entered once, on step 4 (DEC-371): no kind takes one now.
    [Theory]
    [InlineData(PlaceNearbyPlace.InBuilding)]
    [InlineData(PlaceNearbyPlace.InYard)]
    public void NoKindTakesAPlaceWordAnyMore(PlaceNearbyPlace word) =>
        Assert.Equal("place.nearby_place_invalid",
            Assert.Throws<InvalidOperationException>(() => PlaceNearby.Build(PlaceNearbyKind.Metro, null, word)).Message);

    [Fact]
    public void SetNearby_ChecksARowThatCameInThroughRehydrate()
    {
        var place = PlaceCharacteristics.Create(TenantId);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            place.SetNearby([PlaceNearby.Rehydrate(PlaceNearbyKind.Metro, null, null)], "owner", Now));
        var word = Assert.Throws<InvalidOperationException>(() =>
            place.SetNearby([PlaceNearby.Rehydrate(PlaceNearbyKind.Metro, null, PlaceNearbyPlace.InYard)], "owner", Now));

        Assert.Equal("place.nearby_distance_required", ex.Message);
        Assert.Equal("place.nearby_place_invalid", word.Message);
        Assert.Empty(place.Nearby);
    }

    [Fact]
    public void Rehydrate_NeverThrows_ForAValueTheBoundsWouldRefuse()
    {
        var stored = PlaceNearby.Rehydrate(PlaceNearbyKind.Metro, 50_000, null);

        Assert.Equal(50_000, stored.Metres);
    }

    [Fact]
    public void SetNearby_ReplacesTheWholeSet_AndRaisesOneEventEach()
    {
        var place = PlaceCharacteristics.Create(TenantId);
        place.SetNearby([PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 400)], "owner", Now);

        place.SetNearby([PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 150)], "owner", Now);

        Assert.Equal(150, Assert.Single(place.Nearby).Metres);
        Assert.Equal(2, place.DomainEvents.OfType<PlaceNearbyUpdated>().Count());
    }

    [Fact]
    public void SetNearby_EmptyIsValid_NoOpinion()
    {
        var place = PlaceCharacteristics.Create(TenantId);
        place.SetNearby([PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 400)], "owner", Now);

        place.SetNearby([], "owner", Now);

        Assert.Empty(place.Nearby);
    }

    [Fact]
    public void SetNearby_TwoRowsOfOneKind_IsRefused_AndLeavesTheSetUntouched()
    {
        var place = PlaceCharacteristics.Create(TenantId);
        place.SetNearby([PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 400)], "owner", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => place.SetNearby(
            [PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 100), PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 200)], "owner", Now));

        Assert.Equal("place.nearby_duplicate", ex.Message);
        Assert.Equal(400, Assert.Single(place.Nearby).Metres);
        Assert.Single(place.DomainEvents.OfType<PlaceNearbyUpdated>());
    }

    [Fact]
    public void TheEnumNumbers_AreWrittenOut_AndNeverShift()
    {
        Assert.Equal(1, (int)PlaceNearbyKind.Metro);
        Assert.False(Enum.IsDefined((PlaceNearbyKind)2), "2 was Parking and is retired — the number is never reused");
        Assert.False(Enum.IsDefined((PlaceNearbyKind)3), "3 was Shelter and is retired — the number is never reused");
        Assert.Equal(1, (int)PlaceNearbyPlace.InBuilding);
        Assert.Equal(2, (int)PlaceNearbyPlace.InYard);
    }
}
