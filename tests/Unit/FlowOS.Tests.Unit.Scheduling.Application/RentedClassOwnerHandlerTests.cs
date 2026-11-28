// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #11698 (D52-X46) — a person who holds a class in a RENTED hall edits and cancels it themselves; the studio is only its venue. A new time or hall stays inside what they rent.
public sealed class RentedClassOwnerHandlerTests
{
    private static readonly DateTimeOffset Start = new(2099, 5, 4, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();
    private readonly PlatformActorId _renter = PlatformActorId.New();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeHallRepository _halls = new();
    private readonly FakeLeasedHostGrantRepository _grants = new();

    private async Task<Hall> HallAsync(string name = "Камерний зал", int capacity = 12)
    {
        var hall = Hall.Create(_studio, name, capacity);
        await _halls.AddAsync(hall, default);
        return hall;
    }

    private async Task<(ScheduleSlot Class, Hall Hall)> RentedClassAsync()
    {
        var hall = await HallAsync();
        var slot = ScheduleSlot.CreateDraft(null, "Ранкова йога", SlotOwner.Practitioner(_renter), new TimeRange(Start, Start.AddHours(1)), 8, "Hatha");
        slot.PlaceInLeasedHall(_studio, hall.Id);
        slot.OpenBooking(hallCapacity: hall.Capacity, location: hall.Name, nowUtc: Start.AddDays(-3));
        await _slots.AddAsync(slot, default);
        return (slot, hall);
    }

    private void Lease(HallId hall, DateTimeOffset from, DateTimeOffset to) =>
        _grants.Add(LeasedHostGrant.Project(Guid.NewGuid(), _studio, _renter, hall, 0, from, to, Start.AddDays(-10)));

    private UpdateScheduleSlotHandler Update(bool withLeases = true) =>
        new(_slots, _halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(),
            leases: withLeases ? _grants : null);

    private UpdateScheduleSlotCommand Edit(ScheduleSlot slot, DateTimeOffset start, string title = "Ранкова йога", int capacity = 8, HallId? hall = null, PlatformActorId? actor = null) =>
        new(null, slot.Id, title, start, start.AddHours(1), capacity, "Hatha", HallId: hall, RequestingActorId: actor ?? _renter);

    [Fact]
    public async Task TheRenter_CancelsTheirClass_AndTheStudioStaysItsVenue()
    {
        var (slot, hall) = await RentedClassAsync();

        await new CancelSlotHandler(_slots).HandleAsync(new CancelSlotCommand(null, slot.Id, "host.cancelled", _renter), default);

        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
        Assert.Equal(_studio, slot.TenantId);
        Assert.Equal(hall.Id, slot.HallId);
    }

    [Fact]
    public async Task NobodyElse_CancelsOrEditsIt_AndAStudiosOwnClassIsNotOpenedThatWay()
    {
        var (slot, _) = await RentedClassAsync();
        var studios = ScheduleSlot.CreateDraft(_studio, "Клас", timeRange: new TimeRange(Start.AddDays(1), Start.AddDays(1).AddHours(1)), capacity: 8, discipline: "Hatha");
        await _slots.AddAsync(studios, default);
        var cancel = new CancelSlotHandler(_slots);

        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            cancel.HandleAsync(new CancelSlotCommand(null, slot.Id, "host.cancelled", PlatformActorId.New()), default));
        var studiosOwn = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            cancel.HandleAsync(new CancelSlotCommand(null, studios.Id, "host.cancelled", _renter), default));
        var edit = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Update().HandleAsync(Edit(slot, Start, actor: PlatformActorId.New()), default));

        Assert.All([stranger.Message, studiosOwn.Message, edit.Message], m => Assert.Equal("schedule.slot_not_found", m));
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task ANewTimeInsideTheRental_IsSaved_InTheSameHall()
    {
        var (slot, hall) = await RentedClassAsync();
        Lease(hall.Id, Start.AddHours(-1), Start.AddHours(6));

        await Update().HandleAsync(Edit(slot, Start.AddHours(3)), default);

        Assert.Equal(Start.AddHours(3), slot.ScheduledRange.StartUtc);
        Assert.Equal(hall.Id, slot.HallId);
        Assert.Equal(_studio, slot.TenantId);
        Assert.Equal(SlotOwner.Practitioner(_renter), slot.Owner);
    }

    [Fact]
    public async Task ANewTimeOutsideTheRental_IsRefused_AndNothingMoves()
    {
        var (slot, hall) = await RentedClassAsync();
        Lease(hall.Id, Start.AddHours(-1), Start.AddHours(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Update().HandleAsync(Edit(slot, Start.AddHours(3)), default));

        Assert.Equal("schedule.no_lease_for_hall", ex.Message);
        Assert.Equal(Start, slot.ScheduledRange.StartUtc);
    }

    // The rental is asked about when the class MOVES: its words can still be corrected after the rental ended.
    [Fact]
    public async Task AnEditThatMovesNothing_IsSaved_WithNoRentalLeft()
    {
        var (slot, hall) = await RentedClassAsync();

        await Update().HandleAsync(Edit(slot, Start, title: "Вечірня йога"), default);

        Assert.Equal("Вечірня йога", slot.Title);
        Assert.Equal(hall.Id, slot.HallId);
    }

    [Fact]
    public async Task AnotherHall_IsTakenOnlyWhenItIsRentedForThatTime()
    {
        var (slot, hall) = await RentedClassAsync();
        var other = await HallAsync("Світлий зал");
        Lease(hall.Id, Start.AddHours(-1), Start.AddHours(2));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Update().HandleAsync(Edit(slot, Start, hall: other.Id), default));
        Lease(other.Id, Start.AddHours(-1), Start.AddHours(2));
        await Update().HandleAsync(Edit(slot, Start, hall: other.Id), default);

        Assert.Equal("schedule.no_lease_for_hall", refused.Message);
        Assert.Equal(other.Id, slot.HallId);
    }

    [Fact]
    public async Task MoreSeatsThanTheHallHolds_AreRefused()
    {
        var (slot, _) = await RentedClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Update().HandleAsync(Edit(slot, Start, capacity: 20), default));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public async Task AMoveOntoAnotherClassInTheHall_IsRefused()
    {
        var (slot, hall) = await RentedClassAsync();
        Lease(hall.Id, Start.AddHours(-1), Start.AddHours(6));
        await _slots.AddAsync(ScheduleSlot.CreateDraft(_studio, "Клас студії", timeRange: new TimeRange(Start.AddHours(3), Start.AddHours(4)), capacity: 8, discipline: "Hatha", hallId: hall.Id), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Update().HandleAsync(Edit(slot, Start.AddHours(3)), default));

        Assert.StartsWith("schedule.", ex.Message, StringComparison.Ordinal);
        Assert.Equal(Start, slot.ScheduledRange.StartUtc);
    }

    [Fact]
    public async Task AHandlerWithNoRentalReader_MovesNothing()
    {
        var (slot, hall) = await RentedClassAsync();
        Lease(hall.Id, Start.AddHours(-1), Start.AddHours(6));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Update(withLeases: false).HandleAsync(Edit(slot, Start.AddHours(3)), default));

        Assert.Equal("schedule.no_lease_for_hall", ex.Message);
    }
}
