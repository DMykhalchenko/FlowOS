using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #6978 / DEC-163 — the facts OnlineJoinClient gathers (host? enrolled?) and that cancelling a booking revokes access.
public sealed class OnlineJoinClientTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddHours(5);
    private static readonly DateTimeOffset InWindow = Start.AddMinutes(-5);

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();

    private ScheduleSlot StoredOnlineSlot(TenantId? tenant = null, SlotOwner? owner = null)
    {
        var slot = tenant is null && owner is not null
            ? ScheduleSlot.Create(null, "1:1 online", new(Start, Start.AddHours(1)), 1, "Hatha", null,
                eventType: ScheduleEventType.Individual, ownedBy: owner, format: ClassFormat.Online, meetingLink: Room)
            : ScheduleSlot.Create(tenant ?? Studio, "Yoga online", new(Start, Start.AddHours(1)), 12, "Hatha", null,
                format: ClassFormat.Online, meetingLink: Room);
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return slot;
    }

    private OnlineJoinClient ClientAt(DateTimeOffset now)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_slots);
        services.AddSingleton(_instructors);
        services.AddSingleton(_bookings);
        services.AddSingleton(_clients);
        services.AddScoped<IsActorSlotInstructorHandler>();
        services.AddScoped<MarkBookingOnlineJoinedHandler>();
        return new OnlineJoinClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FixedClock(now));
    }

    private static BookingAggregate ConfirmedClientBooking(ScheduleSlot slot, Client client)
    {
        var booking = BookingAggregate.Create(Studio, new BookingClientId(client.Id.Value), new BookingSlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Start, nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false);
        return booking;
    }

    private void LinkedClient(PlatformActorId actor, out Client client)
    {
        client = Client.CreateLinked(Studio, actor, "a@example.com", "Олена");
        _clients.GetByLinkedActorAcrossTenantsAsync(actor, Arg.Any<CancellationToken>()).Returns([client]);
    }

    [Fact]
    public async Task EnrolledClient_InsideTheWindow_GetsTheLink()
    {
        var slot = StoredOnlineSlot();
        var actor = PlatformActorId.New();
        LinkedClient(actor, out var client);
        _bookings.FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetByClientAcrossTenantsAsync(Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>())
            .Returns([ConfirmedClientBooking(slot, client)]);

        var result = await ClientAt(InWindow).GetAsync(slot.Id.Value, actor, CancellationToken.None);

        Assert.Equal(OnlineJoinState.Revealed, result.State);
        Assert.Equal(Room, result.Link!.Value.Value);
    }

    [Fact]
    public async Task ClientWhoCancelled_IsNoLongerAParticipant()
    {
        var slot = StoredOnlineSlot();
        var actor = PlatformActorId.New();
        LinkedClient(actor, out var client);
        var booking = ConfirmedClientBooking(slot, client);
        booking.CancelBecauseClassCancelled(DateTimeOffset.UtcNow);
        _bookings.FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetByClientAcrossTenantsAsync(Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>()).Returns([booking]);

        var result = await ClientAt(InWindow).GetAsync(slot.Id.Value, actor, CancellationToken.None);

        Assert.Equal(OnlineJoinResult.NotAvailable, result);
    }

    [Fact]
    public async Task ClientBookedOnADifferentClass_GetsNothing()
    {
        var slot = StoredOnlineSlot();
        var other = StoredOnlineSlot();
        var actor = PlatformActorId.New();
        LinkedClient(actor, out var client);
        _bookings.FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetByClientAcrossTenantsAsync(Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>())
            .Returns([ConfirmedClientBooking(other, client)]);

        var result = await ClientAt(InWindow).GetAsync(slot.Id.Value, actor, CancellationToken.None);

        Assert.Equal(OnlineJoinResult.NotAvailable, result);
    }

    [Fact]
    public async Task ActorWithNoClientAndNoBooking_GetsNothing()
    {
        var slot = StoredOnlineSlot();
        var actor = PlatformActorId.New();
        _clients.GetByLinkedActorAcrossTenantsAsync(actor, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>()).Returns([]);

        var result = await ClientAt(InWindow).GetAsync(slot.Id.Value, actor, CancellationToken.None);

        Assert.Equal(OnlineJoinResult.NotAvailable, result);
    }

    [Fact]
    public async Task UnknownSlot_IsIndistinguishableFromAStranger()
    {
        var result = await ClientAt(InWindow).GetAsync(Guid.NewGuid(), PlatformActorId.New(), CancellationToken.None);

        Assert.Equal(OnlineJoinResult.NotAvailable, result);
    }

    [Fact]
    public async Task VenuelessEnrolledActor_GetsTheLink()
    {
        var owner = PlatformActorId.New();
        var slot = StoredOnlineSlot(tenant: null, owner: SlotOwner.Practitioner(owner));
        var attendee = PlatformActorId.New();
        var booking = BookingAggregate.CreateForVenuelessEvent(attendee, new BookingSlotId(slot.Id.Value),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false);
        _bookings.FindByActorSubjectAsync(attendee, Arg.Any<CancellationToken>()).Returns([booking]);

        var result = await ClientAt(InWindow).GetAsync(slot.Id.Value, attendee, CancellationToken.None);

        Assert.Equal(OnlineJoinState.Revealed, result.State);
    }

    // DEC-163 item 9 — opening the link is not evidence of presence. The client's container holds no Attendance
    // service, so a reveal that touched one would throw; and it must only ever READ the booking and the slot.
    [Fact]
    public async Task RevealingTheLink_WritesNothing_AndCreatesNoPresence()
    {
        var owner = PlatformActorId.New();
        var slot = StoredOnlineSlot(tenant: null, owner: SlotOwner.Practitioner(owner));
        var attendee = PlatformActorId.New();
        var booking = BookingAggregate.CreateForVenuelessEvent(attendee, new BookingSlotId(slot.Id.Value),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false);
        _bookings.FindByActorSubjectAsync(attendee, Arg.Any<CancellationToken>()).Returns([booking]);

        var result = await ClientAt(InWindow).GetAsync(slot.Id.Value, attendee, CancellationToken.None);

        Assert.Equal(OnlineJoinState.Revealed, result.State);
        Assert.DoesNotContain(booking.DomainEvents, e => e.GetType().Name.Contains("Attend", StringComparison.Ordinal));
        foreach (var call in _bookings.ReceivedCalls().Concat(_slots.ReceivedCalls()))
        {
            var name = call.GetMethodInfo().Name;
            Assert.True(name.StartsWith("Find", StringComparison.Ordinal) || name.StartsWith("Get", StringComparison.Ordinal),
                $"revealing the link called the non-read method {name}");
        }
    }

    [Fact]
    public async Task PractitionerOwner_SeesTheLinkEarly_WithNoBooking()
    {
        var owner = PlatformActorId.New();
        var slot = StoredOnlineSlot(tenant: null, owner: SlotOwner.Practitioner(owner));

        var result = await ClientAt(Start.AddDays(-2)).GetAsync(slot.Id.Value, owner, CancellationToken.None);

        Assert.Equal(OnlineJoinState.Revealed, result.State);
    }

    [Fact]
    public async Task SlotInstructor_IsHostStaff_AndSeesTheLinkEarly()
    {
        var instructorActor = PlatformActorId.New();
        var instructor = StudioInstructor.Create(Studio, "Марія");
        instructor.LinkActor(instructorActor);
        var slot = StoredOnlineSlot();
        slot.AssignInstructor(instructor.Id);
        _instructors.GetByIdsAsync(Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<CancellationToken>()).Returns([instructor]);

        var result = await ClientAt(Start.AddDays(-2)).GetAsync(slot.Id.Value, instructorActor, CancellationToken.None);

        Assert.Equal(OnlineJoinState.Revealed, result.State);
    }

    // #7368 — JoinAsync is GetAsync plus the server step: when the link is revealed to a confirmed participant,
    // it records the join (publishing OnlineJoined) before the browser opens the link.
    [Fact]
    public async Task JoinAsync_EnrolledClientInWindow_RecordsTheJoin_RaisingOnlineJoined()
    {
        var slot = StoredOnlineSlot();
        var actor = PlatformActorId.New();
        LinkedClient(actor, out var client);
        var booking = ConfirmedClientBooking(slot, client);
        _bookings.FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetByClientAcrossTenantsAsync(Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>()).Returns([booking]);
        _bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns([booking]);

        var result = await ClientAt(InWindow).JoinAsync(slot.Id.Value, actor, CancellationToken.None);

        Assert.Equal(OnlineJoinState.Revealed, result.State);
        Assert.Single(booking.DomainEvents.OfType<OnlineJoined>());
        await _bookings.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JoinAsync_Host_SeesTheLink_ButRecordsNothing()
    {
        var owner = PlatformActorId.New();
        var slot = StoredOnlineSlot(tenant: null, owner: SlotOwner.Practitioner(owner));

        var result = await ClientAt(InWindow).JoinAsync(slot.Id.Value, owner, CancellationToken.None);

        Assert.Equal(OnlineJoinState.Revealed, result.State);
        await _bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JoinAsync_WhenNotAParticipant_RecordsNothing()
    {
        var slot = StoredOnlineSlot();
        var actor = PlatformActorId.New();
        LinkedClient(actor, out var client);
        var booking = ConfirmedClientBooking(slot, client);
        booking.CancelBecauseClassCancelled(DateTimeOffset.UtcNow);
        _bookings.FindByActorSubjectAsync(actor, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetByClientAcrossTenantsAsync(Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>()).Returns([booking]);

        var result = await ClientAt(InWindow).JoinAsync(slot.Id.Value, actor, CancellationToken.None);

        Assert.Equal(OnlineJoinResult.NotAvailable, result);
        await _bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #7376 (D17-O6) — «у кімнаті · записані · ще ні»: only the class's host is told, only confirmed bookings count, and «у кімнаті»
    // is those who joined THROUGH FlowOS.
    private void BookingsOfTheClass(ScheduleSlot slot, params BookingAggregate[] bookings) =>
        _bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>()).Returns(bookings);

    [Fact]
    public async Task GetRoomAsync_Host_CountsConfirmedBookings_AndThoseWhoJoinedThroughFlowOS()
    {
        var owner = PlatformActorId.New();
        var slot = StoredOnlineSlot(tenant: null, owner: SlotOwner.Practitioner(owner));
        var joined = ConfirmedClientBooking(slot, Client.Create(Studio, "Олена", "Коваль", email: null, phone: "+380671112233", gdprConsentGiven: true));
        joined.MarkOnlineJoined(DateTimeOffset.UtcNow);
        var notYet = ConfirmedClientBooking(slot, Client.Create(Studio, "Тарас", "Бондар", email: null, phone: "+380671112244", gdprConsentGiven: true));
        var alsoNotYet = ConfirmedClientBooking(slot, Client.Create(Studio, "Ірина", "Новак", email: null, phone: "+380671112255", gdprConsentGiven: true));
        var left = ConfirmedClientBooking(slot, Client.Create(Studio, "Марія", "Гнатюк", email: null, phone: "+380671112266", gdprConsentGiven: true));
        left.MarkOnlineJoined(DateTimeOffset.UtcNow);
        left.CancelBecauseClassCancelled(DateTimeOffset.UtcNow);
        BookingsOfTheClass(slot, joined, notYet, alsoNotYet, left);

        var room = await ClientAt(InWindow).GetRoomAsync(slot.Id.Value, owner, CancellationToken.None);

        Assert.Equal(new OnlineRoomView(InRoom: 1, Booked: 3), room);
        Assert.Equal(2, room!.NotYet);
    }

    [Fact]
    public async Task GetRoomAsync_ForAParticipantOrAStranger_IsNull()
    {
        var owner = PlatformActorId.New();
        var slot = StoredOnlineSlot(tenant: null, owner: SlotOwner.Practitioner(owner));
        BookingsOfTheClass(slot, ConfirmedClientBooking(slot, Client.Create(Studio, "Олена", "Коваль", email: null, phone: "+380671112233", gdprConsentGiven: true)));

        Assert.Null(await ClientAt(InWindow).GetRoomAsync(slot.Id.Value, PlatformActorId.New(), CancellationToken.None));
    }

    [Fact]
    public async Task GetRoomAsync_ForAnInPersonClass_IsNull()
    {
        var owner = PlatformActorId.New();
        var inPerson = ScheduleSlot.Create(null, "Yoga", new(Start, Start.AddHours(1)), 12, "Hatha", null, ownedBy: SlotOwner.Practitioner(owner));
        _slots.FindByIdAsync(inPerson.Id, Arg.Any<CancellationToken>()).Returns(inPerson);

        Assert.Null(await ClientAt(InWindow).GetRoomAsync(inPerson.Id.Value, owner, CancellationToken.None));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
