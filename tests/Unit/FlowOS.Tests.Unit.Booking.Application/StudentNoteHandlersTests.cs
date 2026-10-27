using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7675 / DEC-355 item 11 — set by the student on their own booking, read by the leader, gone with the person.
public sealed class StudentNoteHandlersTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly SlotId Slot = SlotId.New();

    private static async Task<BookingAggregate> Booked(FakeBookingRepository repo, ClientId client, TenantId? tenant = null, SlotId? slot = null)
    {
        var booking = BookingAggregate.Create(
            tenant ?? Tenant, client, slot ?? Slot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddDays(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        await repo.AddAsync(booking, CancellationToken.None);
        return booking;
    }

    [Fact]
    public async Task TheStudent_SetsTheNoteOnTheirOwnBooking()
    {
        var repo = new FakeBookingRepository();
        var client = ClientId.New();
        var booking = await Booked(repo, client);

        await new SetBookingStudentNoteHandler(repo).HandleAsync(
            new SetBookingStudentNoteCommand(Tenant, client, booking.Id, "  коліно  "), CancellationToken.None);

        Assert.Equal("коліно", booking.StudentNote);
    }

    [Fact]
    public async Task ABookingThatIsNotTheCallers_IsNotFound_NotForbidden()
    {
        var repo = new FakeBookingRepository();
        var booking = await Booked(repo, ClientId.New());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetBookingStudentNoteHandler(repo).HandleAsync(
                new SetBookingStudentNoteCommand(Tenant, ClientId.New(), booking.Id, "підглянути"), CancellationToken.None));

        Assert.Equal("booking.not_found", ex.Message);
        Assert.Null(booking.StudentNote);
    }

    [Fact]
    public async Task TheLeaderReadsTheNotesOfTheirClass_NotOfCancelledOrOtherSlots()
    {
        var repo = new FakeBookingRepository();
        var kept = await Booked(repo, ClientId.New());
        var cancelled = await Booked(repo, ClientId.New());
        var otherSlot = await Booked(repo, ClientId.New(), slot: SlotId.New());
        var withoutNote = await Booked(repo, ClientId.New());
        kept.SetStudentNote("коліно", DateTimeOffset.UtcNow);
        cancelled.SetStudentNote("не прийду", DateTimeOffset.UtcNow);
        cancelled.Cancel(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), TimeSpan.FromHours(1), "client.cancel");
        otherSlot.SetStudentNote("інше заняття", DateTimeOffset.UtcNow);

        var notes = await new GetSlotStudentNotesHandler(repo).HandleAsync(
            new GetSlotStudentNotesQuery(Tenant, Slot), CancellationToken.None);

        var note = Assert.Single(notes);
        Assert.Equal(kept.Id, note.BookingId);
        Assert.Equal("коліно", note.Note);
        Assert.Null(withoutNote.StudentNote);
    }

    [Fact]
    public void TheNote_IsOnNoDtoTheSpaceOrAStudentReads()
    {
        // BookingDto is what the space's lists and the student's own screens read: it has no field for the note,
        // so no mapping change can start showing it there by accident.
        var members = typeof(BookingDto).GetProperties().Select(p => p.Name);

        Assert.DoesNotContain(members, n => n.Contains("Note", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ErasingAClient_ClearsTheirNotesOnly_AndAgainChangesNothing()
    {
        var repo = new FakeBookingRepository();
        var erased = ClientId.New();
        var mine = await Booked(repo, erased);
        var someoneElse = await Booked(repo, ClientId.New());
        mine.SetStudentNote("вагітність", DateTimeOffset.UtcNow);
        someoneElse.SetStudentNote("коліно", DateTimeOffset.UtcNow);
        var handler = new EraseStudentNotesHandler(repo);

        var first = await handler.HandleAsync(new EraseClientStudentNotesCommand(Tenant, erased), CancellationToken.None);
        var second = await handler.HandleAsync(new EraseClientStudentNotesCommand(Tenant, erased), CancellationToken.None);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Null(mine.StudentNote);
        Assert.Equal("коліно", someoneElse.StudentNote);
    }

    // #8669 — the typed cancellation reason is personal text and goes with the person; a system code stays.
    [Fact]
    public async Task ErasingAClient_ClearsATypedCancellationReason_AndKeepsASystemCode()
    {
        var repo = new FakeBookingRepository();
        var erased = ClientId.New();
        var classStart = new DateTimeOffset(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);
        var typed = await Booked(repo, erased, slot: SlotId.New());
        var system = await Booked(repo, erased, slot: SlotId.New());
        typed.Cancel(classStart.AddDays(-2), classStart, TimeSpan.FromHours(1), "my knee is injured");
        system.Cancel(classStart.AddDays(-2), classStart, TimeSpan.FromHours(1), "client_request");

        var cleared = await new EraseStudentNotesHandler(repo).HandleAsync(
            new EraseClientStudentNotesCommand(Tenant, erased), CancellationToken.None);

        Assert.Equal(1, cleared);
        Assert.Null(typed.CancellationReasonCode);
        Assert.Equal("client_request", system.CancellationReasonCode);
    }

    [Fact]
    public async Task ErasingAnActor_ClearsTheNotesOfTheirVenuelessBookings()
    {
        var repo = new FakeBookingRepository();
        var actor = PlatformActorId.New();
        var booking = BookingAggregate.CreateForVenuelessEvent(
            actor, SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddDays(1), nowUtc: DateTimeOffset.UtcNow);
        await repo.AddAsync(booking, CancellationToken.None);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        booking.SetStudentNote("алергія на мʼяту", DateTimeOffset.UtcNow);

        var cleared = await new EraseStudentNotesHandler(repo).HandleAsync(
            new EraseActorStudentNotesCommand(actor), CancellationToken.None);

        Assert.Equal(1, cleared);
        Assert.Null(booking.StudentNote);
    }

    // #7480 — the student of a practitioner's class in a rented hall is an actor under the hall's tenant. The account
    // erasure reaches that booking too, because it finds bookings by subject, not by whether a tenant is present.
    [Fact]
    public async Task ErasingAnActor_ClearsTheNotesOfTheirRentedHallBookings()
    {
        var repo = new FakeBookingRepository();
        var actor = PlatformActorId.New();
        var booking = BookingAggregate.CreateForActorOnTenantSlot(
            actor, Tenant, SlotId.New(), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: new DateTimeOffset(2030, 1, 8, 10, 0, 0, TimeSpan.Zero),
            nowUtc: new DateTimeOffset(2030, 1, 5, 10, 0, 0, TimeSpan.Zero));
        await repo.AddAsync(booking, CancellationToken.None);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        booking.SetStudentNote("алергія на мʼяту", new DateTimeOffset(2030, 1, 5, 10, 0, 0, TimeSpan.Zero));

        var cleared = await new EraseStudentNotesHandler(repo).HandleAsync(
            new EraseActorStudentNotesCommand(actor), CancellationToken.None);

        Assert.Equal(1, cleared);
        Assert.Null(booking.StudentNote);
    }
}
