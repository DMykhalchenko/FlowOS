// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #12078 — the account merge's Booking step moves the person's bookings AND, after them, their queue places in halls. The payload is the real event
// serialized, so a rename of its fields breaks this and not only the live drain.
public sealed class PlatformAccountsMergedBookingSubjectHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheRetiredAccountsBookingsAndQueuePlaces_AreBothAskedFor_BookingsFirst()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetAllByActorAcrossTenantsAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        var handler = Handler(bookings, waitlist, new ServiceCollection().BuildServiceProvider());

        await handler.HandleAsync(Merged(survivor, retired), CancellationToken.None);

        await waitlist.Received(1).GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            bookings.FindByActorSubjectAsync(retired, Arg.Any<CancellationToken>());
            waitlist.GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>());
        });
    }

    // #12111 — a retired offer for a class the survivor already holds is withdrawn, and its seat goes straight to the offerer (which asks Scheduling for
    // the slot first): it is not left to lapse two hours later.
    [Fact]
    public async Task AWithdrawnOffersSeat_IsOfferedOnward()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var offer = WaitlistEntry.Join(
            tenant, BookingSubject.OfActor(retired), slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: At.AddDays(30), nowUtc: At.AddDays(-1), bookerHasActiveBooking: false);
        Assert.True(offer.TryPromote(membershipValid: true, BookingId.New(), At.AddDays(30), At.AddDays(-1)));
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        bookings.HasActiveBookingForSlotByActorAsync(survivor, slot, Arg.Any<CancellationToken>()).Returns(true);
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>()).Returns([offer]);
        var slots = Substitute.For<IScheduleSlotRepository>();
        var services = new ServiceCollection()
            .AddSingleton(new WaitlistSeatOfferer(
                new PromoteFromWaitlistHandler(waitlist, bookings), new GetClassAvailabilityQueryHandler(slots), bookings))
            .BuildServiceProvider();

        await Handler(bookings, waitlist, services).HandleAsync(Merged(survivor, retired), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Removed, offer.Status);
        await slots.Received(1).FindAsync(new ScheduleSlotId(slot.Value), tenant, Arg.Any<CancellationToken>());
    }

    private static PlatformAccountsMergedBookingSubjectHandler Handler(IBookingRepository bookings, IWaitlistRepository waitlist, IServiceProvider services) =>
        new(
            new MoveBookingSubjectsOnMergeHandler(bookings, TimeProvider.System),
            new MoveWaitlistEntriesOnMergeHandler(waitlist, bookings, TimeProvider.System),
            services,
            NullLogger<PlatformAccountsMergedBookingSubjectHandler>.Instance);

    private static OutboxMessage Merged(PlatformActorId survivor, PlatformActorId retired) =>
        OutboxMessage.For(
            null,
            typeof(PlatformAccountsMerged).FullName!,
            JsonSerializer.Serialize(new PlatformAccountsMerged(survivor.Value, retired.Value, Guid.NewGuid(), PlatformActorId.New(), At)),
            At);
}
