// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class PlaceUnderNameLineTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 9, 0, 0, TimeSpan.Zero);
    private const string Actor = "host@example.test";
    private const string MetroKey = PlaceCharacteristics.NearbyKeyPrefix + "Metro";

    private static PlaceCharacteristics WithAmenitiesAndMetro()
    {
        var place = PlaceCharacteristics.Create(Tenant);
        place.SetAmenities([PlaceAmenity.Plain("power.backup"), PlaceAmenity.Plain("access.step_free"), PlaceAmenity.Plain("comfort.tea")], [], Actor, Now);
        place.SetNearby([PlaceNearby.AtDistance(PlaceNearbyKind.Metro, 400)], Actor, Now);
        return place;
    }

    [Fact]
    public void TwoOwnKeys_AreKeptInTheOrderTheHostChose()
    {
        var place = WithAmenitiesAndMetro();

        place.SetUnderNameKeys([MetroKey, "power.backup"], Actor, Now);

        Assert.Equal([MetroKey, "power.backup"], place.UnderNameKeys);
        Assert.Contains(place.DomainEvents, e => e is PlaceUnderNameLineUpdated u && u.Keys.SequenceEqual([MetroKey, "power.backup"]));
    }

    [Fact]
    public void AThirdKey_IsRefused_AndTheLineIsUnchanged()
    {
        var place = WithAmenitiesAndMetro();
        place.SetUnderNameKeys(["power.backup"], Actor, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => place.SetUnderNameKeys(["power.backup", "access.step_free", "comfort.tea"], Actor, Now));

        Assert.Equal("place.under_name_limit", ex.Message);
        Assert.Equal(["power.backup"], place.UnderNameKeys);
    }

    [Fact]
    public void ARepeatedKey_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => WithAmenitiesAndMetro().SetUnderNameKeys(["power.backup", "power.backup"], Actor, Now));

        Assert.Equal("place.under_name_duplicate", ex.Message);
    }

    [Theory]
    [InlineData("pool.heated")]
    [InlineData("nearby.Parking")]
    [InlineData("")]
    public void AKeyTheSpaceDoesNotHave_IsRefused(string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => WithAmenitiesAndMetro().SetUnderNameKeys([key], Actor, Now));

        Assert.Equal("place.under_name_key_unknown", ex.Message);
    }

    [Fact]
    public void AnEmptyList_ClearsTheLine()
    {
        var place = WithAmenitiesAndMetro();
        place.SetUnderNameKeys(["power.backup"], Actor, Now);

        place.SetUnderNameKeys([], Actor, Now);

        Assert.Empty(place.UnderNameKeys);
    }

    [Fact]
    public void RemovingTheAmenityOrTheNearbyRow_RemovesItFromTheLine()
    {
        var place = WithAmenitiesAndMetro();
        place.SetUnderNameKeys([MetroKey, "power.backup"], Actor, Now);

        place.SetNearby([], Actor, Now);
        Assert.Equal(["power.backup"], place.UnderNameKeys);

        place.SetAmenities([PlaceAmenity.Plain("comfort.tea")], [], Actor, Now);
        Assert.Empty(place.UnderNameKeys);
    }

    [Fact]
    public void SavingTheSameLineAgain_RaisesNoSecondEvent()
    {
        var place = WithAmenitiesAndMetro();
        place.SetUnderNameKeys(["power.backup"], Actor, Now);
        place.ClearDomainEvents();

        place.SetUnderNameKeys(["power.backup"], Actor, Now);

        Assert.Empty(place.DomainEvents);
    }
}
