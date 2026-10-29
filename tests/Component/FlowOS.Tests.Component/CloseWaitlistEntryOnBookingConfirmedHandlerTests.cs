// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-282 (#8781) — the event a practitioner's student's booking really raises (the hall's tenant, an actor subject, no client) reaches the waitlist:
// the actor's entry is found by SUBJECT and the booking is their answer to the offer. The payload is the real event serialised, not a hand-built shape.
public sealed class CloseWaitlistEntryOnBookingConfirmedHandlerTests
{
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Hall = TenantId.New();
    private static readonly SlotId Slot = SlotId.New();

    private static OutboxMessage Confirmed(TenantId? tenant, BookingSubject subject) =>
        OutboxMessage.For(
            tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(tenant, BookingId.New(), subject, Slot, null, false, Start.AddDays(-1))),
            Start.AddDays(-1));

    private static (CloseWaitlistEntryOnBookingConfirmedHandler Handler, IWaitlistRepository Waitlist) Build(WaitlistEntry? queued, WaitlistEntry? offered)
    {
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.FindQueuedAsync(Arg.Any<TenantId>(), Arg.Any<BookingSubject>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(queued));
        waitlist.FindPromotedAsync(Arg.Any<TenantId>(), Arg.Any<BookingSubject>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(offered));
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(Start.AddDays(-1).AddMinutes(20));
        return (new CloseWaitlistEntryOnBookingConfirmedHandler(new CloseQueuedEntryOnBookingHandler(waitlist, clock)), waitlist);
    }

    private static WaitlistEntry OfferedTo(PlatformActorId actor)
    {
        var entry = WaitlistEntry.Join(
            Hall, BookingSubject.OfActor(actor), Slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Start, nowUtc: Start.AddDays(-2), bookerHasActiveBooking: false);
        entry.TryPromote(membershipValid: true, BookingId.New(), Start, Start.AddDays(-1));
        return entry;
    }

    [Fact]
    public async Task AnActorsBookingUnderTheHallsTenant_AcceptsTheirOffer()
    {
        var actor = PlatformActorId.New();
        var entry = OfferedTo(actor);
        var (handler, waitlist) = Build(queued: null, offered: entry);

        await handler.HandleAsync(Confirmed(Hall, BookingSubject.OfActor(actor)), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Accepted, entry.Status);
        await waitlist.Received(1).FindPromotedAsync(Hall, BookingSubject.OfActor(actor), Slot, Arg.Any<CancellationToken>());
        await waitlist.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A venue-less booking has no tenant and so no queue: nothing is read, nothing is written.
    [Fact]
    public async Task AVenuelessBooking_TouchesNoQueue()
    {
        var (handler, waitlist) = Build(queued: null, offered: null);

        await handler.HandleAsync(Confirmed(null, BookingSubject.OfActor(PlatformActorId.New())), CancellationToken.None);

        await waitlist.DidNotReceiveWithAnyArgs().FindQueuedAsync(default, default(BookingSubject), default, default);
        await waitlist.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    // A client of the studio is found by their client id as before — the subject the handler builds is the client's.
    [Fact]
    public async Task AClientsBooking_LooksUpTheClientsSubject()
    {
        var client = ClientId.New();
        var (handler, waitlist) = Build(queued: null, offered: null);

        await handler.HandleAsync(Confirmed(Hall, BookingSubject.OfClient(client)), CancellationToken.None);

        await waitlist.Received(1).FindQueuedAsync(Hall, BookingSubject.OfClient(client), Slot, Arg.Any<CancellationToken>());
        await waitlist.DidNotReceiveWithAnyArgs().FindPromotedAsync(default, default, default, default);
    }
}
