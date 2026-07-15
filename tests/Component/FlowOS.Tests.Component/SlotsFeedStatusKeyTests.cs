using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #2802: «Заняття» spans past + future, and ScheduleSlotStatus has no terminal state, so a class stays
// BookingOpen after it has run. A PAST booking-open slot must not advertise «Відкрито запис» — it reads
// «Запис закрито» instead. Draft/Cancelled and future booking-open are unaffected.
public sealed class SlotsFeedStatusKeyTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Yesterday = Now.AddDays(-1);
    private static readonly DateTimeOffset Tomorrow = Now.AddDays(1);

    [Fact]
    public void PastBookingOpenSlot_ReadsBookingClosed()
    {
        Assert.Equal(
            "SlotStatus.BookingClosed",
            SlotsFeedSource.StatusKey(nameof(ScheduleSlotStatus.BookingOpen), Yesterday, Now));
    }

    [Fact]
    public void FutureBookingOpenSlot_StaysBookingOpen()
    {
        Assert.Equal(
            "SlotStatus.BookingOpen",
            SlotsFeedSource.StatusKey(nameof(ScheduleSlotStatus.BookingOpen), Tomorrow, Now));
    }

    // A slot whose start is exactly «зараз» has begun — booking is closed.
    [Fact]
    public void BookingOpenSlotStartingNow_ReadsBookingClosed()
    {
        Assert.Equal(
            "SlotStatus.BookingClosed",
            SlotsFeedSource.StatusKey(nameof(ScheduleSlotStatus.BookingOpen), Now, Now));
    }

    [Theory]
    [InlineData(nameof(ScheduleSlotStatus.Draft))]
    [InlineData(nameof(ScheduleSlotStatus.Cancelled))]
    public void NonBookingOpenStatuses_AreNeverReclassified_EvenWhenPast(string status)
    {
        Assert.Equal($"SlotStatus.{status}", SlotsFeedSource.StatusKey(status, Yesterday, Now));
    }
}
