// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #11577 (D52-X43a) — the teacher whose class has NO studio marks «оплачено» on a person's seat. The cases that matter are who may (only the owner of a live class with no studio), what may be marked (a CONFIRMED seat of
// a class that has a price) and that the mark is stored on the booking itself — nothing is charged.
public sealed class OwnClassPaymentClientTests
{
    private static readonly DateTimeOffset Start = new(2099, 3, 14, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-1);

    private sealed class Harness
    {
        public PlatformActorId Teacher { get; } = PlatformActorId.New();
        public ScheduleSlot Slot { get; }
        public BookingAggregate Confirmed { get; }
        public BookingAggregate Requested { get; }
        public OwnClassPaymentClient Client { get; }

        public Harness(bool hasStudio = false, bool open = true, bool cancelled = false, long? price = 30_000)
        {
            Slot = ScheduleSlot.CreateHistoricalFixture(
                hasStudio ? TenantId.New() : null, "Йога в парку", new TimeRange(Start, Start.AddHours(1)), 10, "Yoga", null, priceKopecks: price, ownedBy: SlotOwner.Practitioner(Teacher));
            if (open)
                Slot.OpenBooking(nowUtc: Now);
            if (cancelled)
                Slot.Cancel("test", Now);
            var slotId = new BookingSlotId(Slot.Id.Value);

            Confirmed = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), slotId, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
            Confirmed.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
            Requested = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), slotId, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);

            var bookings = Substitute.For<IBookingRepository>();
            bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([Confirmed, Requested]));
            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.FindByIdAsync(Slot.Id, Arg.Any<CancellationToken>()).Returns(Slot);

            var services = new ServiceCollection();
            services.AddSingleton(bookings);
            services.AddSingleton(slots);
            services.AddScoped(_ => new SetVenuelessBookingPaidOnSiteHandler(bookings));
            Client = new OwnClassPaymentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
        }
    }

    [Fact]
    public async Task TheOwner_MarksAConfirmedSeat_AndTheMarkIsStoredOnTheBooking()
    {
        var h = new Harness();

        var result = await h.Client.MarkPaidOnSiteAsync(h.Teacher.Value, h.Slot.Id.Value, h.Confirmed.Id.Value, CancellationToken.None);

        Assert.Equal(OwnClassPayOutcome.Marked, result.Outcome);
        Assert.NotNull(h.Confirmed.PaidOnSiteAtUtc);
    }

    [Fact]
    public async Task AnyoneButTheOwner_IsNotFound_AndNothingIsMarked()
    {
        var h = new Harness();

        var result = await h.Client.MarkPaidOnSiteAsync(PlatformActorId.New().Value, h.Slot.Id.Value, h.Confirmed.Id.Value, CancellationToken.None);

        Assert.Equal(OwnClassPayOutcome.NotFound, result.Outcome);
        Assert.Null(h.Confirmed.PaidOnSiteAtUtc);
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    public async Task AClassThatHasAStudio_ADraft_AndACancelledOne_AreNotThisDoor(bool hasStudio, bool open, bool cancelled)
    {
        var h = new Harness(hasStudio, open, cancelled);

        var result = await h.Client.MarkPaidOnSiteAsync(h.Teacher.Value, h.Slot.Id.Value, h.Confirmed.Id.Value, CancellationToken.None);

        Assert.Equal(OwnClassPayOutcome.NotFound, result.Outcome);
        Assert.Null(h.Confirmed.PaidOnSiteAtUtc);
    }

    [Fact]
    public async Task AFreeClass_CarriesNoMark_AndSaysWhy()
    {
        var h = new Harness(price: null);

        var result = await h.Client.MarkPaidOnSiteAsync(h.Teacher.Value, h.Slot.Id.Value, h.Confirmed.Id.Value, CancellationToken.None);

        Assert.Equal(OwnClassPayOutcome.Refused, result.Outcome);
        Assert.Equal("booking.invalid_transition", result.Code);
        Assert.Null(h.Confirmed.PaidOnSiteAtUtc);
    }

    [Fact]
    public async Task ASeatThatIsOnlyRequested_IsRefusedByTheDomain()
    {
        var h = new Harness();

        var result = await h.Client.MarkPaidOnSiteAsync(h.Teacher.Value, h.Slot.Id.Value, h.Requested.Id.Value, CancellationToken.None);

        Assert.Equal(OwnClassPayOutcome.Refused, result.Outcome);
        Assert.Equal("booking.invalid_transition", result.Code);
        Assert.Null(h.Requested.PaidOnSiteAtUtc);
    }

    [Fact]
    public async Task ABookingThatIsNotOnThisClass_IsNotFound()
    {
        var h = new Harness();

        var result = await h.Client.MarkPaidOnSiteAsync(h.Teacher.Value, h.Slot.Id.Value, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(OwnClassPayOutcome.NotFound, result.Outcome);
    }
}
