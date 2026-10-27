// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// #7480 layer 3, group 1 — a practitioner's class in a rented hall is booked by a PlatformActor under the TENANT
// OF THE PLACE. The studio's readers must see that booking without a studio Client to name: the roster counts it,
// the leader's notes carry the subject, and neither throws on ClientId.
public sealed class RentedSlotBookingReadersTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly SlotId Slot = SlotId.New();
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate RentedBooking(PlatformActorId student, TenantId? tenant = null)
    {
        var booking = BookingAggregate.CreateForActorOnTenantSlot(
            student, tenant ?? Hall, Slot, slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        return booking;
    }

    private static BookingAggregate ClientBooking(ClientId client)
    {
        var booking = BookingAggregate.Create(
            Hall, client, Slot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    private static IBookingRepository Repository(params BookingAggregate[] held)
    {
        var bookings = Substitute.For<IBookingRepository>();
        bookings.GetBySlotAsync(Hall, Slot, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>(held));
        bookings.GetActiveSlotIdsByClientsAsync(Hall, Arg.Any<IReadOnlyCollection<ClientId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<ClientId, IReadOnlyList<SlotId>>>(
                new Dictionary<ClientId, IReadOnlyList<SlotId>>()));
        return bookings;
    }

    private static IWaitlistRepository EmptyWaitlist()
    {
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetQueuedBySlotAsync(Hall, Slot, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<WaitlistEntry>>([]));
        return waitlist;
    }

    [Fact]
    public async Task Roster_CountsARentedSeat_AndListsNoRowForIt()
    {
        var client = ClientId.New();
        var bookings = Repository(ClientBooking(client), RentedBooking(PlatformActorId.New()), RentedBooking(PlatformActorId.New()));

        var roster = await new GetClassRosterHandler(bookings, EmptyWaitlist())
            .HandleAsync(new GetClassRosterQuery(Hall, Slot), CancellationToken.None);

        Assert.Equal(2, roster.ActorSeatCount);
        Assert.Equal(client, Assert.Single(roster.Entries).ClientId);
    }

    [Fact]
    public async Task Roster_DoesNotCountACancelledRentedSeat()
    {
        var gone = RentedBooking(PlatformActorId.New());
        gone.Cancel(Now, Now.AddDays(1), TimeSpan.FromHours(2), "client_request");
        var bookings = Repository(gone, RentedBooking(PlatformActorId.New()));

        var roster = await new GetClassRosterHandler(bookings, EmptyWaitlist())
            .HandleAsync(new GetClassRosterQuery(Hall, Slot), CancellationToken.None);

        Assert.Equal(1, roster.ActorSeatCount);
        Assert.Empty(roster.Entries);
    }

    [Fact]
    public async Task Roster_ForAnotherTenant_SeesNoRentedSeatOfThisHall()
    {
        var other = TenantId.New();
        var bookings = Repository(RentedBooking(PlatformActorId.New()));
        bookings.GetBySlotAsync(other, Slot, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<BookingAggregate>>([]));

        var roster = await new GetClassRosterHandler(bookings, EmptyWaitlist())
            .HandleAsync(new GetClassRosterQuery(other, Slot), CancellationToken.None);

        Assert.Equal(0, roster.ActorSeatCount);
    }

    [Fact]
    public async Task Notes_OfARentedBooking_CarryTheActorSubject_AndDoNotThrow()
    {
        var student = PlatformActorId.New();
        var rented = RentedBooking(student);
        rented.SetStudentNote("коліно", Now);
        var bookings = Repository(rented);

        var notes = await new GetSlotStudentNotesHandler(bookings)
            .HandleAsync(new GetSlotStudentNotesQuery(Hall, Slot), CancellationToken.None);

        var note = Assert.Single(notes);
        Assert.Equal(BookingSubjectKind.PlatformActor, note.Subject.Kind);
        Assert.Equal(student.Value, note.Subject.Id);
        Assert.Equal("коліно", note.Note);
    }
}
