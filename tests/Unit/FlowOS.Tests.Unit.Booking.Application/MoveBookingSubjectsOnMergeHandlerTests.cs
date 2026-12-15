// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

public sealed class MoveBookingSubjectsOnMergeHandlerTests
{
    private static readonly SlotId Slot = new(Guid.NewGuid());
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();

    [Fact]
    public async Task Handle_MovesAVenuelessBookingSubjectFromRetiredToSurvivor()
    {
        var repository = new FakeBookingRepository();
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.From(RetiredAccountId), Slot, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow);
        await repository.AddAsync(booking, CancellationToken.None);
        var handler = new MoveBookingSubjectsOnMergeHandler(repository);

        await handler.HandleAsync(
            new MoveBookingSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(BookingSubjectKind.PlatformActor, booking.SubjectKind);
        Assert.Equal(SurvivorAccountId, booking.SubjectId);
    }

    [Fact]
    public async Task Handle_WhenRetiredAccountHasNoVenuelessBooking_IsANoOp()
    {
        var repository = new FakeBookingRepository();
        var bystanderAccountId = Guid.NewGuid();
        var now = new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero);
        var bystander = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.From(bystanderAccountId), Slot, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, now.AddHours(1), now);
        await repository.AddAsync(bystander, CancellationToken.None);
        var eventsBefore = bystander.DomainEvents.Count;
        var handler = new MoveBookingSubjectsOnMergeHandler(repository);

        await handler.HandleAsync(
            new MoveBookingSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(0, repository.SaveCount);
        Assert.Equal(bystanderAccountId, bystander.SubjectId);
        Assert.Equal(eventsBefore, bystander.DomainEvents.Count);
        Assert.Empty(await repository.FindByActorSubjectAsync(PlatformActorId.From(SurvivorAccountId), CancellationToken.None));
        Assert.Empty(await repository.FindByActorSubjectAsync(PlatformActorId.From(RetiredAccountId), CancellationToken.None));
    }

    [Fact]
    public async Task Handle_RunTwice_IsIdempotent()
    {
        var repository = new FakeBookingRepository();
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.From(RetiredAccountId), Slot, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow);
        await repository.AddAsync(booking, CancellationToken.None);
        var handler = new MoveBookingSubjectsOnMergeHandler(repository);
        var command = new MoveBookingSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(SurvivorAccountId, booking.SubjectId);
    }

    [Fact]
    public async Task Handle_WhenSurvivorAlreadyHasAnActiveBookingForTheSameSlot_SkipsThatRowRatherThanThrowing()
    {
        var repository = new FakeBookingRepository();
        var survivorBooking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.From(SurvivorAccountId), Slot, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow);
        survivorBooking.Confirm(remainingCapacity: 10, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        await repository.AddAsync(survivorBooking, CancellationToken.None);

        var retiredBooking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.From(RetiredAccountId), Slot, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow);
        retiredBooking.Confirm(remainingCapacity: 10, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        await repository.AddAsync(retiredBooking, CancellationToken.None);

        var handler = new MoveBookingSubjectsOnMergeHandler(repository);

        await handler.HandleAsync(
            new MoveBookingSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(RetiredAccountId, retiredBooking.SubjectId);
        Assert.Equal(SurvivorAccountId, survivorBooking.SubjectId);
    }

    private static readonly DateTimeOffset Booked = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static async Task<(FakeBookingRepository Repository, BookingAggregate Survivor, BookingAggregate Retired)> BothHoldTheClassAsync()
    {
        var repository = new FakeBookingRepository();
        var survivor = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.From(SurvivorAccountId), Slot, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero), Booked);
        survivor.Confirm(remainingCapacity: 10, duplicateActiveBooking: false, Booked);
        var retired = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.From(RetiredAccountId), Slot, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero), Booked);
        retired.Confirm(remainingCapacity: 10, duplicateActiveBooking: false, Booked);
        await repository.AddAsync(survivor, CancellationToken.None);
        await repository.AddAsync(retired, CancellationToken.None);
        return (repository, survivor, retired);
    }

    [Fact]
    public async Task Handle_ADuplicateOfAClassStillToCome_IsCancelledByTheMerge_AndTheSurvivorsSeatStays()
    {
        var (repository, survivor, retired) = await BothHoldTheClassAsync();
        var starts = new Dictionary<SlotId, DateTimeOffset> { [Slot] = new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero) };

        await new MoveBookingSubjectsOnMergeHandler(repository).HandleAsync(
            new MoveBookingSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId, starts), CancellationToken.None);

        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Cancelled, retired.Status);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.AccountMergeDuplicate, retired.CancellationReasonCode);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, survivor.Status);
        Assert.Equal(RetiredAccountId, retired.SubjectId);
    }

    [Fact]
    public async Task Handle_ADuplicateOfAClassThatHasBegun_IsLeftWhereItIs()
    {
        var (repository, _, retired) = await BothHoldTheClassAsync();
        var starts = new Dictionary<SlotId, DateTimeOffset> { [Slot] = new DateTimeOffset(2020, 1, 1, 9, 0, 0, TimeSpan.Zero) };

        await new MoveBookingSubjectsOnMergeHandler(repository).HandleAsync(
            new MoveBookingSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId, starts), CancellationToken.None);

        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, retired.Status);
        Assert.Equal(RetiredAccountId, retired.SubjectId);
    }

    [Fact]
    public async Task Handle_ADuplicateWhoseStartWasNotBrought_IsLeftWhereItIs()
    {
        var (repository, _, retired) = await BothHoldTheClassAsync();

        await new MoveBookingSubjectsOnMergeHandler(repository).HandleAsync(
            new MoveBookingSubjectsOnMergeCommand(SurvivorAccountId, RetiredAccountId, new Dictionary<SlotId, DateTimeOffset>()), CancellationToken.None);

        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, retired.Status);
    }
}
