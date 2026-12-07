// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63b (#12320 layer 3): a request fits a space when ONE of its halls for rent has room for the people at a price the ceiling reaches
// on every day, at the time and for the length the teacher asked.
public sealed class SpaceHallSeekFitTests
{
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    private static SpaceHallSeekClient.SeekHall Hall(int capacity, long day, long evening = 0, bool weekendAllDay = false) =>
        new(capacity, RentalTerms.Create(
            TenantId.New(), null, day, evening == 0 ? day : evening, new TimeOnly(18, 0), 22 * 60, weekendAllDay, ConfirmationMode.Manual, 48, [],
            RentalHours.AllDay, true, new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero)));

    private static HallSeekRequestForHostDto Request(int people, long? ceiling, HallSeekDays days = HallSeekDays.Monday, TimeOnly? time = null,
        HallSeekPartsOfDay parts = HallSeekPartsOfDay.None, HallSeekDuration duration = HallSeekDuration.OneHour) => new(
        Guid.NewGuid(), PlatformActorId.New(), new HallSeekWhen(days, parts, time ?? (parts == HallSeekPartsOfDay.None ? new TimeOnly(12, 0) : null)),
        new HallSeekPlace("kyiv", null), duration, HallSeekArrangement.OneOff, ceiling, people, [], null);

    [Theory]
    [InlineData(10, 40_000L, true)]
    [InlineData(10, null, true)]
    [InlineData(10, 29_999L, false)]
    [InlineData(15, null, false)]
    public void ARequest_FitsWhenOneHallHasTheRoomAtThePrice(int people, long? ceiling, bool fits)
    {
        var halls = new List<SpaceHallSeekClient.SeekHall> { Hall(12, 30_000) };

        Assert.Equal(fits, SpaceHallSeekClient.Fits(Request(people, ceiling), halls, Kyiv));
    }

    [Fact]
    public void ABigHallThatIsTooDear_AndACheapOneThatIsTooSmall_DoNotAddUpToAFit()
    {
        var halls = new List<SpaceHallSeekClient.SeekHall> { Hall(20, 60_000), Hall(6, 20_000) };

        Assert.False(SpaceHallSeekClient.Fits(Request(12, 40_000), halls, Kyiv));
    }

    [Fact]
    public void ASpaceWithNoHallForRent_FitsNothing() =>
        Assert.False(SpaceHallSeekClient.Fits(Request(1, null), [], Kyiv));

    [Fact]
    public void AnEveningRequest_IsJudgedByTheEveningTariff_NotTheDayOne()
    {
        var halls = new List<SpaceHallSeekClient.SeekHall> { Hall(12, 30_000, 50_000) };

        Assert.False(SpaceHallSeekClient.Fits(Request(10, 40_000, HallSeekDays.Tuesday, new TimeOnly(19, 0)), halls, Kyiv));
        Assert.True(SpaceHallSeekClient.Fits(Request(10, 40_000, HallSeekDays.Tuesday, new TimeOnly(12, 0)), halls, Kyiv));
        Assert.True(SpaceHallSeekClient.Fits(Request(10, 50_000, HallSeekDays.Tuesday, new TimeOnly(19, 0)), halls, Kyiv));
    }

    [Fact]
    public void ARequestForAnEveningPartOfDay_IsJudgedByTheEveningTariff() =>
        Assert.False(SpaceHallSeekClient.Fits(
            Request(10, 40_000, HallSeekDays.Tuesday, parts: HallSeekPartsOfDay.Evening), [Hall(12, 30_000, 50_000)], Kyiv));

    [Fact]
    public void AWindowThatRunsIntoTheEvening_IsPricedByTheMinute()
    {
        // 17:00-19:00 is one hour at 300 and one at 500: 400 an hour, so a ceiling of 400 reaches it and 399 does not.
        var halls = new List<SpaceHallSeekClient.SeekHall> { Hall(12, 30_000, 50_000) };
        var start = new TimeOnly(17, 0);

        Assert.True(SpaceHallSeekClient.Fits(Request(10, 40_000, time: start, duration: HallSeekDuration.TwoHours), halls, Kyiv));
        Assert.False(SpaceHallSeekClient.Fits(Request(10, 39_900, time: start, duration: HallSeekDuration.TwoHours), halls, Kyiv));
    }

    [Fact]
    public void ADearWeekendDay_AmongTheAskedDays_MakesItNotAFit()
    {
        var halls = new List<SpaceHallSeekClient.SeekHall> { Hall(12, 30_000, 50_000, weekendAllDay: true) };

        Assert.True(SpaceHallSeekClient.Fits(Request(10, 40_000, HallSeekDays.Monday | HallSeekDays.Wednesday), halls, Kyiv));
        Assert.False(SpaceHallSeekClient.Fits(Request(10, 40_000, HallSeekDays.Monday | HallSeekDays.Saturday), halls, Kyiv));
    }

    // The host may also offer the half hour after the asked start, which can cross into the evening tariff: asked 17:00 for 1.5 h with the evening from 18:00,
    // the 17:00 window has 30 evening minutes (55 000), the 17:30 one has 60 (65 000).
    [Fact]
    public void ALaterWindowThatCrossesIntoTheEveningTariff_CanBeAboveTheCeilingTheAskedOneReaches()
    {
        var hall = Hall(12, 30_000, 50_000);
        var request = Request(10, 36_667, HallSeekDays.Tuesday, new TimeOnly(17, 0), duration: HallSeekDuration.OneAndHalfHours);

        Assert.True(SpaceHallSeekClient.Fits(request, [hall], Kyiv));
        Assert.True(SpaceHallSeekClient.WithinCeilingAt(hall.Terms, request, new TimeOnly(17, 0), Kyiv));
        Assert.False(SpaceHallSeekClient.WithinCeilingAt(hall.Terms, request, new TimeOnly(17, 30), Kyiv));
    }
}
