using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Conversations;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7874 (INV-PRIV-003) — the two rules that make a class chosen by the SENDER safe to draw for the READER: the card shows what THIS reader
// may see (and a class they may not, a draft, an invitation-only class of someone else and an unknown id are ONE answer), and a class can
// be attached only by someone with a right to it.
public sealed class ClassCardAccessTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly TenantId OtherStudio = TenantId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(2);

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly IHallRepository _halls = Substitute.For<IHallRepository>();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly PlatformActorId _stranger = PlatformActorId.New();

    private IServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_slots);
        services.AddSingleton(_halls);
        services.AddSingleton(_bookings);
        services.AddSingleton(_clients);
        services.AddSingleton(_tenants);
        return services.BuildServiceProvider();
    }

    private ScheduleSlot Stored(bool open = true, bool byInvitation = false, TenantId? tenant = null, SlotOwner? owner = null, HallId? hall = null)
    {
        var slot = ScheduleSlot.Create(
            owner is { Kind: SlotOwnerKind.Practitioner } ? null : tenant ?? Studio, "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), byInvitation ? 1 : 10, "Yoga", hall,
            eventType: byInvitation ? ScheduleEventType.Individual : ScheduleEventType.Class, location: owner is { Kind: SlotOwnerKind.Practitioner } ? "Park" : null, ownedBy: owner, byInvitation: byInvitation);
        if (open)
            slot.OpenBooking();
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        return slot;
    }

    private void Booked(ScheduleSlot slot, PlatformActorId person, bool confirmed = true)
    {
        var client = Client.CreateLinked(Studio, person, "a@example.com", "Олена");
        _clients.GetByLinkedActorAcrossTenantsAsync(person, Arg.Any<CancellationToken>()).Returns([client]);
        var booking = BookingAggregate.Create(
            Studio, new BookingClientId(client.Id.Value), new BookingSlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: DateTimeOffset.UtcNow);
        if (confirmed)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        _bookings.FindByActorSubjectAsync(person, Arg.Any<CancellationToken>()).Returns([]);
        _bookings.GetByClientAcrossTenantsAsync(Arg.Any<BookingClientId>(), Arg.Any<CancellationToken>()).Returns([booking]);
    }

    private Task<ClassCard?> ReadAsync(Guid classId, PlatformActorId? reader = null, ConversationParty? readingAs = null)
    {
        var who = reader ?? _stranger;
        return ClassCardAccess.ResolveForReaderAsync(Services(), who, readingAs ?? ConversationParty.Person(who), classId, CancellationToken.None);
    }

    private Task<bool> MayAttachAsync(Guid classId, PlatformActorId author, ConversationParty? writingAs = null) =>
        ClassCardAccess.SenderMayAttachAsync(Services(), author, writingAs ?? ConversationParty.Person(author), classId, CancellationToken.None);

    [Fact]
    public async Task AnOpenPublicClass_IsShownToAnyReader_WithItsTitleAndTime()
    {
        var slot = Stored();

        var card = await ReadAsync(slot.Id.Value);

        Assert.NotNull(card);
        Assert.Equal("Вечірня віньяса", card.Title);
        Assert.Equal(Start, card.StartUtc);
        Assert.False(card.IsCancelled);
    }

    [Fact]
    public async Task TheHallNameIsThePlace_WhenTheClassHasAHall()
    {
        var hall = Hall.Create(Studio, "Зал «Лотос»", 12);
        _halls.FindAsync(hall.Id, Studio, Arg.Any<CancellationToken>()).Returns(hall);
        var slot = Stored(hall: hall.Id);

        var card = await ReadAsync(slot.Id.Value);

        Assert.Equal("Зал «Лотос»", card!.Place);
    }

    // Owner, 2026-10-17: the card carries the set of a feed row — the hall AND the space, and for an online class just «онлайн».
    [Fact]
    public async Task TheSpacesNameComesWithTheCard_ForTheLineHallAndSpace()
    {
        _tenants.FindAsync(Studio, Arg.Any<CancellationToken>()).Returns(Tenant.Create(Studio, "Простір Дихання", "dyhannia"));
        var slot = Stored();

        var card = await ReadAsync(slot.Id.Value);

        Assert.Equal("Простір Дихання", card!.SpaceName);
        Assert.False(card.IsOnline);
    }

    [Fact]
    public async Task AnOnlineClass_IsMarkedOnline_AndHasNoHallOrTypedPlace()
    {
        var slot = ScheduleSlot.Create(
            Studio, "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), 10, "Yoga", null,
            format: ClassFormat.Online, meetingLink: "https://meet.example.com/room");
        slot.OpenBooking();
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);

        var card = await ReadAsync(slot.Id.Value);

        Assert.True(card!.IsOnline);
        Assert.Null(card.Place);
    }

    [Fact]
    public async Task AnUnknownId_IsTheUnavailableLabel()
        => Assert.Null(await ReadAsync(Guid.NewGuid()));

    [Fact]
    public async Task ADraft_IsUnavailable_EvenToTheStaffOfItsSpace()
    {
        var slot = Stored(open: false);

        Assert.Null(await ReadAsync(slot.Id.Value));
        Assert.Null(await ReadAsync(slot.Id.Value, readingAs: ConversationParty.Space(Studio)));
    }

    [Fact]
    public async Task AnInvitationOnlyClassOfAnotherStudio_IsUnavailable_TheSameAnswerAsAMissingClass()
    {
        var slot = Stored(byInvitation: true, tenant: OtherStudio);

        var stranger = await ReadAsync(slot.Id.Value);
        var missing = await ReadAsync(Guid.NewGuid());

        Assert.Null(stranger);
        Assert.Equal(missing, stranger);
    }

    [Fact]
    public async Task AnInvitationOnlyClass_IsShownToSomebodyBookedInIt()
    {
        var slot = Stored(byInvitation: true);
        var guest = PlatformActorId.New();
        Booked(slot, guest);

        Assert.NotNull(await ReadAsync(slot.Id.Value, guest));
    }

    [Fact]
    public async Task AnInvitationOnlyClass_IsShownToTheSpaceThatOwnsIt_AndNotToAnotherSpace()
    {
        var slot = Stored(byInvitation: true, tenant: Studio);
        var host = PlatformActorId.New();

        Assert.NotNull(await ReadAsync(slot.Id.Value, host, ConversationParty.Space(Studio)));
        Assert.Null(await ReadAsync(slot.Id.Value, host, ConversationParty.Space(OtherStudio)));
    }

    [Fact]
    public async Task APractitionersOwnClass_IsShownToThem_EvenByInvitation_AndNotToAStranger()
    {
        var owner = PlatformActorId.New();
        var slot = Stored(byInvitation: true, owner: SlotOwner.Practitioner(owner));

        Assert.NotNull(await ReadAsync(slot.Id.Value, owner));
        Assert.Null(await ReadAsync(slot.Id.Value));
    }

    [Fact]
    public async Task ACancelledClass_IsToldToTheStaffAndTheBooked_AndToNobodyElse()
    {
        var slot = Stored();
        slot.Cancel("host_cancelled", DateTimeOffset.UtcNow);
        var guest = PlatformActorId.New();
        Booked(slot, guest);

        var forTheBooked = await ReadAsync(slot.Id.Value, guest);
        var forAStranger = await ReadAsync(slot.Id.Value);

        Assert.True(forTheBooked!.IsCancelled);
        Assert.Null(forAStranger);
    }

    // Cancelling a class cancels its bookings, so a test for a CONFIRMED booking would hide the cancellation from the people it was cancelled on.
    [Fact]
    public async Task ACancelledClass_IsStillToldToSomebodyWhoseBookingIsNoLongerConfirmed()
    {
        var slot = Stored();
        slot.Cancel("host_cancelled", DateTimeOffset.UtcNow);
        var formerlyBooked = PlatformActorId.New();
        Booked(slot, formerlyBooked, confirmed: false);

        var card = await ReadAsync(slot.Id.Value, formerlyBooked);

        Assert.True(card!.IsCancelled);
    }

    [Fact]
    public async Task AnOpenInvitationOnlyClass_IsNotShownOnAnUnconfirmedBooking()
    {
        var slot = Stored(byInvitation: true);
        var requested = PlatformActorId.New();
        Booked(slot, requested, confirmed: false);

        Assert.Null(await ReadAsync(slot.Id.Value, requested));
    }

    [Fact]
    public async Task TheSender_MayAttachAClassOfTheSpaceTheyWriteFor_OrOneTheyAreBookedIn()
    {
        var slot = Stored(byInvitation: true);
        var host = PlatformActorId.New();
        var guest = PlatformActorId.New();
        Booked(slot, guest);

        Assert.True(await MayAttachAsync(slot.Id.Value, host, ConversationParty.Space(Studio)));
        Assert.True(await MayAttachAsync(slot.Id.Value, guest));
    }

    [Fact]
    public async Task TheSender_MayNotAttach_AClassOfAnotherSpace_OneTheyAreNotIn_APublicOneTheyHaveNothingToDoWith_ADraft_OrAnUnknownId()
    {
        var publicClass = Stored();
        var draft = Stored(open: false);
        var host = PlatformActorId.New();

        Assert.False(await MayAttachAsync(publicClass.Id.Value, _stranger));
        Assert.False(await MayAttachAsync(publicClass.Id.Value, host, ConversationParty.Space(OtherStudio)));
        Assert.False(await MayAttachAsync(draft.Id.Value, host, ConversationParty.Space(Studio)));
        Assert.False(await MayAttachAsync(Guid.NewGuid(), host, ConversationParty.Space(Studio)));
    }
}
