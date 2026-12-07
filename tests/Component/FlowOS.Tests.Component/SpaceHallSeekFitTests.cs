// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63b (#12320 layer 3): a request fits a space when ONE of its halls for rent has room for the people at a price the ceiling reaches.
public sealed class SpaceHallSeekFitTests
{
    private static HallSeekRequestForHostDto Request(int people, long? ceiling) => new(
        Guid.NewGuid(), PlatformActorId.New(), new HallSeekWhen(HallSeekDays.Monday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)),
        new HallSeekPlace("kyiv", null), HallSeekDuration.OneHour, HallSeekArrangement.OneOff, ceiling, people, [], null);

    [Theory]
    [InlineData(10, 40_000L, true)]
    [InlineData(10, null, true)]
    [InlineData(10, 29_999L, false)]
    [InlineData(15, null, false)]
    public void ARequest_FitsWhenOneHallHasTheRoomAtThePrice(int people, long? ceiling, bool fits)
    {
        var halls = new List<(int Capacity, long HourPriceKopecks)> { (12, 30_000) };

        Assert.Equal(fits, SpaceHallSeekClient.Fits(Request(people, ceiling), halls));
    }

    [Fact]
    public void ABigHallThatIsTooDear_AndACheapOneThatIsTooSmall_DoNotAddUpToAFit()
    {
        var halls = new List<(int Capacity, long HourPriceKopecks)> { (20, 60_000), (6, 20_000) };

        Assert.False(SpaceHallSeekClient.Fits(Request(12, 40_000), halls));
    }

    [Fact]
    public void ASpaceWithNoHallForRent_FitsNothing() =>
        Assert.False(SpaceHallSeekClient.Fits(Request(1, null), []));
}
