// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class PlacePowerOutageQueueTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static PlaceCharacteristics Place() => PlaceCharacteristics.Create(new TenantId(Guid.NewGuid()));

    [Fact]
    public void AQueueIsStored_AndRaisesOneEvent()
    {
        var place = Place();

        place.SetPowerOutageQueue("GPV3.1", "owner", Now);

        Assert.Equal("GPV3.1", place.PowerOutageQueue);
        var raised = Assert.IsType<PowerOutageQueueUpdated>(Assert.Single(place.DomainEvents));
        Assert.Equal(("GPV3.1", "owner"), (raised.Queue, raised.Actor));
    }

    [Fact]
    public void ThePlaceStartsWithNoQueue_ThatIsNotDeclared()
    {
        Assert.Null(Place().PowerOutageQueue);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankValue_ClearsTheQueue(string? blank)
    {
        var place = Place();
        place.SetPowerOutageQueue("GPV3.1", "owner", Now);
        place.ClearDomainEvents();

        place.SetPowerOutageQueue(blank, "owner", Now);

        Assert.Null(place.PowerOutageQueue);
        Assert.Single(place.DomainEvents);
    }

    [Fact]
    public void TheSameValueAgain_ChangesNothing_AndRaisesNothing()
    {
        var place = Place();
        place.SetPowerOutageQueue("GPV3.1", "owner", Now);
        place.ClearDomainEvents();

        place.SetPowerOutageQueue(" GPV3.1 ", "owner", Now);

        Assert.Empty(place.DomainEvents);
    }

    [Fact]
    public void ClearingAnEmptyQueue_RaisesNothing()
    {
        var place = Place();

        place.SetPowerOutageQueue(null, "owner", Now);

        Assert.Empty(place.DomainEvents);
    }

    [Theory]
    [InlineData("GPV 3.1")]
    [InlineData("GPV3,1")]
    [InlineData("<script>")]
    [InlineData("Черга3")]
    public void AKeyWithCharactersTheSourceNeverUses_IsRefused(string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Place().SetPowerOutageQueue(key, "owner", Now));

        Assert.Equal("place.power_outage_queue_invalid", ex.Message);
    }

    [Fact]
    public void AKeyLongerThanTheLimit_IsRefused()
    {
        var tooLong = new string('A', PlaceCharacteristics.MaxPowerOutageQueueLength + 1);

        Assert.Throws<InvalidOperationException>(() => Place().SetPowerOutageQueue(tooLong, "owner", Now));
        Place().SetPowerOutageQueue(new string('A', PlaceCharacteristics.MaxPowerOutageQueueLength), "owner", Now);
    }
}
