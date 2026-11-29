// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #7480 layer 3, group 5 — a practitioner's class in a rented hall. The studio that owns the hall reads its tenant window and must
// never read the people of a class it only rents the room for; the practitioner reads both kinds in their own window and cancels the
// actor's booking as the slot's owner. REAL BookingAdminClient over substituted repositories, so removing the filter turns this red.
public sealed class BookingAdminClientRentedHallTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Booked = new(2030, 1, 5, 10, 0, 0, TimeSpan.Zero);

    private sealed class Fixture
    {
        public required BookingAdminClient Client { get; init; }
        public required PlatformActorId Owner { get; init; }
        public required BookingAggregate ClientBooking { get; init; }
        public required BookingAggregate ActorBooking { get; init; }
        public required IBookingRepository Bookings { get; init; }
        public required ScheduleSlot Slot { get; init; }
    }

    private static Fixture Setup(bool routeByOwner = true, bool confidential = false)
    {
        var owner = PlatformActorId.New();
        var slot = ScheduleSlot.CreateHistoricalFixture(
            Hall, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: SlotOwner.Practitioner(owner));
        if (confidential)
            slot.SetConfidential(true, leaderOwnsTheData: true, hasBookings: false);
        var slotId = new BookingSlotId(slot.Id.Value);

        var crmClient = Client.Create(Hall, "Анна", "Коваль", gdprConsentGiven: true);
        var clientBooking = BookingAggregate.Create(
            Hall, new BookingClientId(crmClient.Id.Value), slotId, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Booked);
        clientBooking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var student = PlatformActorId.New();
        var actorBooking = BookingAggregate.CreateForActorOnTenantSlot(
            student, Hall, slotId, slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Start, nowUtc: Booked);
        actorBooking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetInWindowAsync(Hall, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([slot]));
        slots.GetOwnedOrLedInWindowAsync(owner, Arg.Any<IReadOnlyList<StudioInstructorId>>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([slot]));
        slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);
        slots.FindAsync(slot.Id, Hall, Arg.Any<CancellationToken>()).Returns(slot);

        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StudioInstructor>>([]));

        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([clientBooking, actorBooking]));

        var clients = Substitute.For<IClientRepository>();
        clients.GetByIdsAsync(Hall, Arg.Any<IReadOnlyCollection<CrmClientId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Client>>([crmClient]));

        var services = new ServiceCollection()
            .AddSingleton<IReleaseFlagGate>(routeByOwner ? new OnlyReleaseFlagGate(ReleaseFlags.BookingRouteByOwner) : new OffReleaseFlagGate())
            .AddSingleton(slots)
            .AddSingleton(instructors)
            .AddSingleton(bookings)
            .AddSingleton(clients)
            .AddSingleton(Substitute.For<IHallRepository>())
            .AddSingleton(Substitute.For<IStudentClient>())
            .AddSingleton(Substitute.For<IPractitionerClient>())
            .AddSingleton(Substitute.For<IPractitionerProfileRepository>())
            .AddScoped<GetSlotsByIdsQueryHandler>()
            .AddScoped<SlotStartLookup>()
            .AddScoped<GetTenantSlotsInWindowQueryHandler>()
            .AddScoped<GetTeacherSlotsInWindowQueryHandler>()
            .AddScoped<GetBookingsForSlotsQueryHandler>()
            .AddScoped<GetClientsByIdsQueryHandler>()
            .AddScoped<GetOwnPractitionerProfileHandler>()
            .AddScoped<CancelVenuelessBookingHandler>()
            .BuildServiceProvider();

        return new Fixture
        {
            Client = new BookingAdminClient(services.GetRequiredService<IServiceScopeFactory>()),
            Owner = owner,
            ClientBooking = clientBooking,
            ActorBooking = actorBooking,
            Bookings = bookings,
            Slot = slot,
        };
    }

    private static readonly DateTimeOffset From = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2030, 2, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TheStudiosWindow_ListsTheClientBooking_AndNeverTheStudentsOfARentedClass()
    {
        var f = Setup();

        var view = await f.Client.GetInWindowAsync(Hall, From, To, CancellationToken.None);

        Assert.Equal(f.ClientBooking.Id.Value, Assert.Single(view).BookingId);
    }

    [Fact]
    public async Task ThePractitionersWindow_ListsBothTheClientAndTheActorBooking()
    {
        var f = Setup();

        var view = await f.Client.GetForTeacherInWindowAsync(f.Owner, From, To, CancellationToken.None);

        Assert.Equal(
            new[] { f.ClientBooking.Id.Value, f.ActorBooking.Id.Value }.Order(),
            view.Select(v => v.BookingId).Order());
    }

    [Fact]
    public async Task TheSlotsOwner_CancelsTheActorBookingOfARentedSlot_OnTheirOwnWindow()
    {
        var f = Setup();

        await f.Client.CancelVenuelessBookingAsync(
            f.Owner, f.ActorBooking.Id.Value, f.ActorBooking.SlotId.Value, "client_request", CancellationToken.None);

        Assert.Equal(BookingStatus.Cancelled, f.ActorBooking.Status);
        await f.Bookings.Received().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SomeoneWhoDoesNotOwnTheSlot_CannotCancelIt()
    {
        var f = Setup();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => f.Client.CancelVenuelessBookingAsync(
            PlatformActorId.New(), f.ActorBooking.Id.Value, f.ActorBooking.SlotId.Value, "client_request", CancellationToken.None));

        Assert.Equal("booking.cancel_not_slot_owner", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, f.ActorBooking.Status);
    }

    // #11767, DEC-276 — the host of the hall has no door to the people of a teacher's class: the studio-client booking is refused, and nothing is saved.
    // #11776 — a confidential class is on the actor route with Release.Booking.RouteByOwner off too. The open door with the flag off is
    // RouteByOwnerStudioDoorsTests, on the real graph.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task TheHostOfTheHall_CannotBookAStudioClientOnATeachersClass(bool routeByOwner, bool confidential)
    {
        var f = Setup(routeByOwner, confidential);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => f.Client.CreateBookingAsync(
            Hall, f.ClientBooking.ClientId.Value, f.Slot.Id.Value, 10, CancellationToken.None));

        Assert.Equal("booking.slot_not_found", ex.Message);
        await f.Bookings.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
