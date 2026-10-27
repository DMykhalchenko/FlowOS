using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// DEC-377 / #8294 — slice 1b: the Booking and CRM side of the person · occurrence read model. Every payload is the SERIALIZED REAL
// event, taken from the aggregate that raised it.
public sealed class OccurrenceRelationBookingHandlersTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Start = Now.AddDays(3);
    private readonly TenantId _studio = TenantId.New();
    private readonly ScheduleSlotId _slot = ScheduleSlotId.New();
    private readonly FakePersonOccurrenceRelationRepository _rows = new();
    private readonly OccurrenceRelationHandler _relations;
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IWaitlistRepository _waitlist = Substitute.For<IWaitlistRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly OccurrenceRelationActorResolver _actors;
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly Client _client;

    public OccurrenceRelationBookingHandlersTests()
    {
        _rows.SlotStarts[_slot] = Start;
        _relations = new OccurrenceRelationHandler(
            _rows, Substitute.For<IScheduleSlotRepository>(), Substitute.For<IStudioInstructorRepository>(), TimeProvider.System);
        _actors = new OccurrenceRelationActorResolver(_clients);
        _client = Client.CreateLinked(_studio, _person, $"{Guid.NewGuid():N}@example.test", "Ірина");
        _clients.FindAsync(Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId>(), _studio, Arg.Any<CancellationToken>()).Returns(_client);
    }

    private static OutboxMessage Message(object domainEvent, TenantId? tenant = null) =>
        OutboxMessage.For(tenant, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), DateTimeOffset.UtcNow);

    private BookingAggregate ConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            _studio, new BookingClientId(_client.Id.Value), new BookingSlotId(_slot.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        _bookings.FindAsync(booking.Id, _studio, Arg.Any<CancellationToken>()).Returns(booking);
        return booking;
    }

    private T EventOf<T>(BookingAggregate booking) => booking.DomainEvents.OfType<T>().Last();

    private BookingConfirmedOccurrenceRelationHandler OnConfirmed() => new(_relations, _bookings, _actors);

    private BookingCancelledOccurrenceRelationHandler OnCancelled() => new(_relations, _bookings, _actors);

    [Fact]
    public async Task BookingConfirmed_OfALinkedClient_MarksThePersonBooked()
    {
        var booking = ConfirmedBooking();

        await OnConfirmed().HandleAsync(Message(EventOf<BookingConfirmed>(booking), _studio), CancellationToken.None);

        var row = Assert.Single(_rows.Rows);
        Assert.Equal((_person, _slot, OccurrenceRelationFlags.Booked), (row.ActorId, row.SlotId, row.Flags));
    }

    [Fact]
    public async Task BookingCancelled_ClearsIt()
    {
        var booking = ConfirmedBooking();
        await OnConfirmed().HandleAsync(Message(EventOf<BookingConfirmed>(booking), _studio), CancellationToken.None);
        booking.Cancel(Now.AddMinutes(1), Start, TimeSpan.Zero, "client_request");

        await OnCancelled().HandleAsync(Message(EventOf<BookingCancelled>(booking), _studio), CancellationToken.None);

        Assert.Empty(_rows.Rows);
    }

    // The review point of slice 1a, applied here: the confirmation arriving AFTER the booking was cancelled (a retry) must not bring the flag back.
    [Fact]
    public async Task ALateBookingConfirmed_AfterTheCancellation_DoesNotSetTheFlag()
    {
        var booking = ConfirmedBooking();
        var confirmed = Message(EventOf<BookingConfirmed>(booking), _studio);
        booking.Cancel(Now.AddMinutes(1), Start, TimeSpan.Zero, "client_request");

        await OnConfirmed().HandleAsync(confirmed, CancellationToken.None);

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task ABookingOfAClientWithNoAccount_WritesNothing()
    {
        var booking = ConfirmedBooking();
        _clients.FindAsync(Arg.Any<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId>(), _studio, Arg.Any<CancellationToken>())
            .Returns(Client.Create(_studio, "Іван", "Петренко", gdprConsentGiven: true));

        await OnConfirmed().HandleAsync(Message(EventOf<BookingConfirmed>(booking), _studio), CancellationToken.None);

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task AVenuelessBookingOfAnAccount_UsesTheEventsVerb_BecauseThereIsNoTenantToReReadItBy()
    {
        var confirmed = new BookingConfirmed(null, BookingId.New(), BookingSubject.OfActor(_person), new BookingSlotId(_slot.Value), null, false, Now);
        var cancelled = new BookingCancelled(null, confirmed.BookingId, confirmed.Subject, confirmed.SlotId, Now, "client_request");

        await OnConfirmed().HandleAsync(Message(confirmed), CancellationToken.None);
        Assert.Equal((_person, OccurrenceRelationFlags.Booked), (Assert.Single(_rows.Rows).ActorId, Assert.Single(_rows.Rows).Flags));

        await OnCancelled().HandleAsync(Message(cancelled), CancellationToken.None);
        Assert.Empty(_rows.Rows);
    }

    // The first booking events carry only the tenant and the booking id. Found on staging 2026-10-22: 33 of them made the rebuild fail (a null
    // subject), so the rebuild rolled back rather than commit half a table. They are read through the booking itself.
    private static OutboxMessage Legacy(string eventType, TenantId tenant, BookingId booking) =>
        OutboxMessage.For(
            tenant,
            eventType,
            $"{{\"TenantId\":{{\"Value\":\"{tenant.Value}\"}},\"BookingId\":{{\"Value\":\"{booking.Value}\"}},\"OccurredAtUtc\":\"2026-07-29T19:20:57.7439597+00:00\"}}",
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task ALegacyBookingConfirmed_WithOnlyTheTenantAndTheBookingId_IsReadThroughTheBooking()
    {
        var booking = ConfirmedBooking();

        await OnConfirmed().HandleAsync(Legacy(typeof(BookingConfirmed).FullName!, _studio, booking.Id), CancellationToken.None);

        var row = Assert.Single(_rows.Rows);
        Assert.Equal((_person, _slot, OccurrenceRelationFlags.Booked), (row.ActorId, row.SlotId, row.Flags));
    }

    [Fact]
    public async Task ALegacyBookingCancelled_ClearsIt_AndALegacyEventForAMissingBooking_IsSkipped()
    {
        var booking = ConfirmedBooking();
        await OnConfirmed().HandleAsync(Message(EventOf<BookingConfirmed>(booking), _studio), CancellationToken.None);
        booking.Cancel(Now.AddMinutes(1), Start, TimeSpan.Zero, "client_request");

        await OnCancelled().HandleAsync(Legacy(typeof(BookingCancelled).FullName!, _studio, booking.Id), CancellationToken.None);
        Assert.Empty(_rows.Rows);

        await OnConfirmed().HandleAsync(Legacy(typeof(BookingConfirmed).FullName!, _studio, BookingId.New()), CancellationToken.None);
        Assert.Empty(_rows.Rows);
    }

    private WaitlistEntry Queued()
    {
        var entry = WaitlistEntry.Join(
            _studio, new BookingClientId(_client.Id.Value), new BookingSlotId(_slot.Value), bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Start, nowUtc: Now, bookerHasActiveBooking: false);
        _waitlist.FindAsync(entry.Id, _studio, Arg.Any<CancellationToken>()).Returns(entry);
        return entry;
    }

    [Fact]
    public async Task JoiningTheQueue_MarksThePersonWaitlisted_AndLeavingItClearsIt()
    {
        var entry = Queued();
        await new WaitlistEntryCreatedOccurrenceRelationHandler(_relations, _waitlist, _actors)
            .HandleAsync(Message(entry.DomainEvents.OfType<WaitlistEntryCreated>().Single(), _studio), CancellationToken.None);
        Assert.Equal(OccurrenceRelationFlags.Waitlisted, Assert.Single(_rows.Rows).Flags);

        entry.ClearDomainEvents();
        entry.Remove("client_requested", Now);
        await new WaitlistEntryRemovedOccurrenceRelationHandler(_relations, _waitlist, _actors)
            .HandleAsync(Message(entry.DomainEvents.OfType<WaitlistEntryRemoved>().Single(), _studio), CancellationToken.None);

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task AnOfferedSeat_IsNotTheQueueAnyMore_AndAnExpiredOfferReturnsThePersonToIt()
    {
        var entry = Queued();
        var handler = new WaitlistEntryCreatedOccurrenceRelationHandler(_relations, _waitlist, _actors);
        await handler.HandleAsync(Message(entry.DomainEvents.OfType<WaitlistEntryCreated>().Single(), _studio), CancellationToken.None);
        entry.ClearDomainEvents();

        entry.TryPromote(membershipValid: true, BookingId.New(), Start, Now);
        await new WaitlistPromotedOccurrenceRelationHandler(_relations, _waitlist, _actors)
            .HandleAsync(Message(entry.DomainEvents.OfType<WaitlistPromoted>().Single(), _studio), CancellationToken.None);
        Assert.Empty(_rows.Rows);

        entry.ClearDomainEvents();
        entry.ExpirePromotion(Now.AddHours(3));
        await new WaitlistPromotionExpiredOccurrenceRelationHandler(_relations, _waitlist, _actors)
            .HandleAsync(Message(entry.DomainEvents.OfType<WaitlistPromotionExpired>().Single(), _studio), CancellationToken.None);
        Assert.Equal(OccurrenceRelationFlags.Waitlisted, Assert.Single(_rows.Rows).Flags);
    }

    [Fact]
    public async Task AnAcceptedInvitation_GivesThePersonTheirComingBookingsAndQueuePlaces_NotThePastOnes()
    {
        var booking = ConfirmedBooking();
        var pastSlot = ScheduleSlotId.New();
        _rows.SlotStarts[pastSlot] = Now.AddDays(-5);
        var past = BookingAggregate.Create(
            _studio, new BookingClientId(_client.Id.Value), new BookingSlotId(pastSlot.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(-5), nowUtc: Now.AddDays(-6));
        past.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        _bookings.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<BookingClientId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([booking, past]);
        var queuedSlot = ScheduleSlotId.New();
        _rows.SlotStarts[queuedSlot] = Start.AddDays(1);
        var entry = WaitlistEntry.Join(
            _studio, new BookingClientId(_client.Id.Value), new BookingSlotId(queuedSlot.Value), bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: Start.AddDays(1), nowUtc: Now, bookerHasActiveBooking: false);
        _waitlist.GetQueuedByClientsAcrossTenantsAsync(Arg.Any<IReadOnlyCollection<BookingClientId>>(), Arg.Any<CancellationToken>()).Returns([entry]);
        var accepted = new ClientInvitationAccepted(_studio, _client.Id, ClientInvitationId.New(), _person, Now);

        await new ClientInvitationAcceptedOccurrenceRelationHandler(_relations, _bookings, _waitlist)
            .HandleAsync(Message(accepted, _studio), CancellationToken.None);

        Assert.Equal(
            [(_slot, OccurrenceRelationFlags.Booked), (queuedSlot, OccurrenceRelationFlags.Waitlisted)],
            _rows.Rows.Select(r => (r.SlotId, r.Flags)).OrderBy(r => r.Flags));
    }
}
