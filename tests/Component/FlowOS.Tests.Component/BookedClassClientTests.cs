// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #14101 — whose booking is written on and moved, and where to. The caller names only classes, so each rule is the server's.
public sealed class BookedClassClientTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly IEventDetailClient _events = Substitute.For<IEventDetailClient>();
    private readonly IRescheduleClient _moves = Substitute.For<IRescheduleClient>();
    private readonly IBookingStudentNoteClient _notes = Substitute.For<IBookingStudentNoteClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly Guid _space = Guid.NewGuid();
    private readonly Guid _slot = Guid.NewGuid();
    private readonly Guid _to = Guid.NewGuid();
    private readonly Guid _booking = Guid.NewGuid();

    private BookedClassClient Client() => new(
        _events, Substitute.For<IEventAccessClient>(), Substitute.For<IStudentMembershipsClient>(), Substitute.For<IReleaseFlagGate>(), _notes, _moves, new ClassSeriesDates(new EmptySeriesDatesClient(), new OffReleaseFlagGate(), NullLogger<ClassSeriesDates>.Instance), new StoppedClock(), NullLogger<BookedClassClient>.Instance);

    private EventDetailViewModel Class(Guid slot, Guid? space, int booked = 2, double startsInHours = 30, long? price = 30000) =>
        new(slot, "Vinyasa flow", Now.AddHours(startsInHours), Now.AddHours(startsInHours + 1), "Простір Дихання", space, "Марія Бондар", Guid.NewGuid(), 10, booked, "BookingOpen", "Зала 1", price);

    private void Hold(EventDetailViewModel model, bool byActor = false)
    {
        _events.GetMyBookingIdAsync(_slot, _actor, Arg.Any<CancellationToken>()).Returns(_booking);
        _events.GetAsync(_slot, Arg.Any<CancellationToken>()).Returns(model);
        _events.IsMyBookingActorKeyedAsync(_booking, _actor, Arg.Any<CancellationToken>()).Returns(byActor);
        _moves.RescheduleAsync(_slot, _booking, _to, _actor, Arg.Any<CancellationToken>()).Returns(RescheduleOutcome.Rescheduled);
        _notes.SetAsync(_space, _booking, _actor, "x", Arg.Any<CancellationToken>()).Returns(true);
    }

    private void Offer(params AvailableSlotDto[] slots) =>
        _moves.GetCandidateSlotsAsync(_space, _slot, Now, Now.AddDays(30), Arg.Any<CancellationToken>()).Returns(slots);

    private AvailableSlotDto Slot(long? price = 30000, bool confidential = false) =>
        new(_to, "Hatha", Now.AddDays(2), Now.AddDays(2).AddHours(1), 10, 4, PriceKopecks: price, Confidential: confidential, HallName: "Зала 1");

    private async Task AssertNothingMovedAsync(RescheduleOutcome expected)
    {
        Assert.Equal(expected, await Client().MoveAsync(_actor, _slot, _to, CancellationToken.None));
        await _moves.DidNotReceiveWithAnyArgs().RescheduleAsync(default, default, default, default, default);
    }

    [Fact]
    public async Task ABookingOfTheSpace_IsMoved_AndTakesANote()
    {
        Hold(Class(_slot, _space));
        Offer(Slot());

        Assert.Equal(RescheduleOutcome.Rescheduled, await Client().MoveAsync(_actor, _slot, _to, CancellationToken.None));
        Assert.True(await Client().SetNoteAsync(_actor, _slot, "x", CancellationToken.None));
        var target = Assert.Single(await Client().GetMoveTargetsAsync(_actor, _slot, CancellationToken.None));
        Assert.Equal(new BookingMoveTarget(_to, "Hatha", Now.AddDays(2), "Зала 1", false, 10, 6), target);
    }

    [Fact]
    public async Task WithoutABookingOfTheirs_NothingIsWrittenMovedOrListed()
    {
        _events.GetAsync(_slot, Arg.Any<CancellationToken>()).Returns(Class(_slot, _space));
        Offer(Slot());

        await AssertNothingMovedAsync(RescheduleOutcome.NotFound);
        Assert.False(await Client().SetNoteAsync(_actor, _slot, "x", CancellationToken.None));
        Assert.Empty(await Client().GetMoveTargetsAsync(_actor, _slot, CancellationToken.None));
        await _notes.DidNotReceiveWithAnyArgs().SetAsync(default, default, default, default, default);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ABookingTheSpaceDoesNotHold_IsNotMoved(bool noSpace, bool byActor)
    {
        Hold(Class(_slot, noSpace ? null : _space), byActor);
        Offer(Slot());

        await AssertNothingMovedAsync(RescheduleOutcome.NotFound);
        Assert.False(await Client().SetNoteAsync(_actor, _slot, "x", CancellationToken.None));
        Assert.Empty(await Client().GetMoveTargetsAsync(_actor, _slot, CancellationToken.None));
    }

    // The new place is taken first, so a class that has begun would leave the person with both.
    [Fact]
    public async Task AClassThatHasBegun_IsNotLeft()
    {
        Hold(Class(_slot, _space, startsInHours: -0.1));
        Offer(Slot());

        await AssertNothingMovedAsync(RescheduleOutcome.NotFound);
        Assert.Empty(await Client().GetMoveTargetsAsync(_actor, _slot, CancellationToken.None));
    }

    [Theory]
    [InlineData(true, 10, RescheduleOutcome.NewSlotFull)]
    [InlineData(true, 2, RescheduleOutcome.NotFound)]    // not offered: by invitation, a draft, hidden
    [InlineData(false, 10, RescheduleOutcome.NotFound)]  // of another space
    public async Task AClassTheStepDoesNotOffer_IsNotMovedTo(bool sameSpace, int booked, RescheduleOutcome expected)
    {
        Hold(Class(_slot, _space));
        Offer();
        _events.GetAsync(_to, Arg.Any<CancellationToken>()).Returns(Class(_to, sameSpace ? _space : Guid.NewGuid(), booked));

        await AssertNothingMovedAsync(expected);
    }

    [Theory]
    [InlineData(BookingPaymentMark.Paid, 35000, 5000)]
    [InlineData(BookingPaymentMark.Paid, 20000, -10000)]
    [InlineData(BookingPaymentMark.Membership, 35000, 0)]
    public async Task ThePriceDifference_IsToTheClassBooked_AndNoneOnAMembership(BookingPaymentMark mark, long price, long difference)
    {
        Hold(Class(_slot, _space));
        Offer(Slot(price, confidential: true));
        _events.GetBookingPaymentStateAsync(_slot, _booking, Arg.Any<CancellationToken>()).Returns(new BookingPaymentState(default, 30000, CanPay: false, HasOutstandingDebt: false, mark));

        var target = Assert.Single(await Client().GetMoveTargetsAsync(_actor, _slot, CancellationToken.None));
        Assert.Equal((difference, (int?)null), (target.PriceDifferenceKopecks, target.Booked));
    }
}
