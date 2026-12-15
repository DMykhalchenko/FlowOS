// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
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
            bookings.FindByActorSubjectAsync(retired, Arg.Any<CancellationToken>()); // the read that brings the classes' starts (#8674)
            bookings.FindByActorSubjectAsync(retired, Arg.Any<CancellationToken>()); // the step's own
            waitlist.GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>());
        });
    }

    // #12111 — a retired offer for a class the survivor already holds is withdrawn, and its seat goes straight to the offerer (which asks Scheduling for
    // the slot first): it is not left to lapse two hours later. Its «take the seat» item is closed at the merge for BOTH people, because the account merge's
    // notifications step may already have moved it to the survivor — unless the survivor holds a live offer of their own, whose item stays.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWithdrawnOffersSeat_IsOfferedOnward_AndItsItemClosed(bool survivorHasOwnOffer)
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var offer = OfferFor(tenant, BookingSubject.OfActor(retired), slot);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        bookings.HasActiveBookingForSlotByActorAsync(survivor, slot, Arg.Any<CancellationToken>()).Returns(!survivorHasOwnOffer);
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>()).Returns([offer]);
        if (survivorHasOwnOffer)
            waitlist.FindPromotedAsync(tenant, BookingSubject.OfActor(survivor), slot, Arg.Any<CancellationToken>())
                .Returns(OfferFor(tenant, BookingSubject.OfActor(survivor), slot));
        var slots = Substitute.For<IScheduleSlotRepository>();
        var items = Substitute.For<IActionItemRepository>();
        items.GetOpenBySubjectAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ActionItem>)[]);
        var services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(waitlist)
            .AddSingleton(new ResolveActionItemsHandler(items))
            .AddSingleton(new WaitlistSeatOfferer(
                new PromoteFromWaitlistHandler(waitlist, bookings), new GetClassAvailabilityQueryHandler(slots), bookings))
            .BuildServiceProvider();

        await Handler(bookings, waitlist, services).HandleAsync(Merged(survivor, retired), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Removed, offer.Status);
        await slots.Received(1).FindAsync(new ScheduleSlotId(slot.Value), tenant, Arg.Any<CancellationToken>());
        await items.Received(1).GetOpenBySubjectAsync(
            ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, slot.Value, RecipientRef.ForActor(retired.Value).ToString(), Arg.Any<CancellationToken>());
        await items.Received(survivorHasOwnOffer ? 0 : 1).GetOpenBySubjectAsync(
            ActionItemType.TakeSeat, ActionItemSubjectKind.Slot, slot.Value, RecipientRef.ForActor(survivor.Value).ToString(), Arg.Any<CancellationToken>());
    }

    // #12115 review — an item that cannot be closed does not keep the seat from the next person.
    [Fact]
    public async Task AFailedItemClose_StillOffersTheSeatOnward()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var tenant = TenantId.New();
        var slot = SlotId.New();
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns([]);
        bookings.HasActiveBookingForSlotByActorAsync(survivor, slot, Arg.Any<CancellationToken>()).Returns(true);
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetAllByActorAcrossTenantsAsync(retired, Arg.Any<CancellationToken>()).Returns([OfferFor(tenant, BookingSubject.OfActor(retired), slot)]);
        var slots = Substitute.For<IScheduleSlotRepository>();
        var items = Substitute.For<IActionItemRepository>();
        items.GetOpenBySubjectAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<ActionItem>>(_ => throw new InvalidOperationException("store down"));
        var services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(waitlist)
            .AddSingleton(new ResolveActionItemsHandler(items))
            .AddSingleton(new WaitlistSeatOfferer(
                new PromoteFromWaitlistHandler(waitlist, bookings), new GetClassAvailabilityQueryHandler(slots), bookings))
            .BuildServiceProvider();

        await Handler(bookings, waitlist, services).HandleAsync(Merged(survivor, retired), CancellationToken.None);

        await slots.Received(1).FindAsync(new ScheduleSlotId(slot.Value), tenant, Arg.Any<CancellationToken>());
    }

    private static WaitlistEntry OfferFor(TenantId tenant, BookingSubject subject, SlotId slot)
    {
        var entry = WaitlistEntry.Join(
            tenant, subject, slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false,
            slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: At.AddDays(30), nowUtc: At.AddDays(-1), bookerHasActiveBooking: false);
        Assert.True(entry.TryPromote(membershipValid: true, BookingId.New(), At.AddDays(30), At.AddDays(-1)));
        return entry;
    }

    private static PlatformAccountsMergedBookingSubjectHandler Handler(IBookingRepository bookings, IWaitlistRepository waitlist, IServiceProvider services) =>
        new(
            new MoveBookingSubjectsOnMergeHandler(bookings, TimeProvider.System),
            new MoveWaitlistEntriesOnMergeHandler(waitlist, bookings, TimeProvider.System),
            bookings,
            NoSlotStarts(),
            services,
            NullLogger<PlatformAccountsMergedBookingSubjectHandler>.Instance);

    private static IScheduleSlotStartLookup NoSlotStarts()
    {
        var starts = Substitute.For<IScheduleSlotStartLookup>();
        starts.GetStartsAsync(Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<ScheduleSlotId, DateTimeOffset>());
        return starts;
    }

    private static OutboxMessage Merged(PlatformActorId survivor, PlatformActorId retired) =>
        OutboxMessage.For(
            null,
            typeof(PlatformAccountsMerged).FullName!,
            JsonSerializer.Serialize(new PlatformAccountsMerged(survivor.Value, retired.Value, Guid.NewGuid(), PlatformActorId.New(), At)),
            At);
}
