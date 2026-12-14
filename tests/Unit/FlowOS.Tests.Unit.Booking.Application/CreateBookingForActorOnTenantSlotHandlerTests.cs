using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7480 / DEC-276 — the booking of a practitioner's class in a studio's hall: the student's actor, the hall's tenant, no studio Client.
public sealed class CreateBookingForActorOnTenantSlotHandlerTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly DateTimeOffset Now = new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static CreateBookingForActorOnTenantSlotCommand Command(
        PlatformActorId actor, SlotId slot, int capacity = 5, bool ownerIsPractitioner = true) =>
        new(actor, Hall, slot, capacity, ownerIsPractitioner, BookerIsSlotInstructor: false, Start, SlotStatusIsBookingOpen: true) { Author = BookingAuthor.Person };

    [Fact]
    public async Task BooksTheStudentsActorUnderTheHallsTenant_ConfirmedAndWithoutAStudioClient()
    {
        var repo = new FakeBookingRepository();
        var actor = PlatformActorId.New();
        var slot = SlotId.New();

        var dto = await new CreateBookingForActorOnTenantSlotHandler(repo, new FixedClock())
            .HandleAsync(Command(actor, slot), CancellationToken.None);

        Assert.Equal(actor.Value, dto.ParticipantActorId);
        var stored = Assert.Single(await repo.GetBySlotAsync(Hall, slot, CancellationToken.None));
        Assert.Equal(BookingSubjectKind.PlatformActor, stored.SubjectKind);
        Assert.Equal(Hall, stored.TenantIdOrNull);
        Assert.Equal(BookingStatus.Confirmed, stored.Status);
    }

    [Fact]
    public async Task ASlotThatIsNotAPractitionersIsRefused_AndNothingIsStored()
    {
        var repo = new FakeBookingRepository();
        var slot = SlotId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateBookingForActorOnTenantSlotHandler(repo, new FixedClock())
                .HandleAsync(Command(PlatformActorId.New(), slot, ownerIsPractitioner: false), CancellationToken.None));

        Assert.Equal("booking.actor_subject_requires_practitioner_slot", ex.Message);
        Assert.Empty(await repo.GetBySlotAsync(Hall, slot, CancellationToken.None));
    }

    [Fact]
    public async Task TheSameActorCannotHoldTwoActiveBookingsOnOneSlot()
    {
        var repo = new FakeBookingRepository();
        var actor = PlatformActorId.New();
        var slot = SlotId.New();
        var handler = new CreateBookingForActorOnTenantSlotHandler(repo, new FixedClock());
        await handler.HandleAsync(Command(actor, slot), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(Command(actor, slot), CancellationToken.None));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
    }

    [Fact]
    public async Task AFullClassRefusesTheNextStudent()
    {
        var repo = new FakeBookingRepository();
        var slot = SlotId.New();
        var handler = new CreateBookingForActorOnTenantSlotHandler(repo, new FixedClock());
        await handler.HandleAsync(Command(PlatformActorId.New(), slot, capacity: 1), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(Command(PlatformActorId.New(), slot, capacity: 1), CancellationToken.None));

        Assert.Equal("booking.class_is_full", ex.Message);
    }
}
