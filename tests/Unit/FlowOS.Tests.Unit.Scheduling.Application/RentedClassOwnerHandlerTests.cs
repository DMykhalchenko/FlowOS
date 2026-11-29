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

    // #11718 (owner 29.11) — a class the renter holds in a rented hall that an alarm moved waits for its new time, which its owner chooses, inside what they rent.
    private async Task<(ScheduleSlot Class, Hall Hall)> MovedRentedClassAsync()
    {
        var (slot, hall) = await RentedClassAsync();
        var alarm = Start.AddMinutes(10);
        slot.EnterAlarm(alarm);
        slot.MoveFromAlarm(alarm.AddMinutes(50));
        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
        return (slot, hall);
    }

    private ChooseNewTimeHandler Choose(bool withLeases = true) => new(_slots, new FixedNow(Start.AddDays(1)), _halls, withLeases ? _grants : null);

    private Modules.Scheduling.Application.Queries.SuggestNewTimeHandler Suggest() => new(_slots, _halls, _grants);

    private sealed class FixedNow(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public async Task TheRenter_ChoosesTheNewTimeOfAMovedClass_InsideTheRental_AndItReopensInTheSameHall()
    {
        var (slot, hall) = await MovedRentedClassAsync();
        var later = Start.AddDays(7);
        Lease(hall.Id, later.AddHours(-1), later.AddHours(3));

        var result = await Choose().HandleAsync(new ChooseNewTimeCommand(null, slot.Id, new TimeRange(later, later.AddHours(1)), _renter), default);

        Assert.Equal("BookingOpen", result.Status);
        Assert.Equal(later, slot.ScheduledRange.StartUtc);
        Assert.Equal(hall.Id, slot.HallId);
        Assert.Equal(_studio, slot.TenantId);
        Assert.Equal(SlotOwner.Practitioner(_renter), slot.Owner);
    }

    [Fact]
    public async Task ANewTimeOutsideTheRental_IsRefusedForTheMovedClass_AndItStaysWaiting()
    {
        var (slot, hall) = await MovedRentedClassAsync();
        var later = Start.AddDays(7);
        Lease(hall.Id, later.AddHours(-1), later.AddMinutes(30));    // the rental ends before the class would

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Choose().HandleAsync(new ChooseNewTimeCommand(null, slot.Id, new TimeRange(later, later.AddHours(1)), _renter), default));

        Assert.Equal("schedule.no_lease_for_hall", ex.Message);
        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
    }

    [Fact]
    public async Task WithNoLeasePortAtAll_TheChoiceIsRefused_NotWaivedThrough()
    {
        var (slot, _) = await MovedRentedClassAsync();
        var later = Start.AddDays(7);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Choose(withLeases: false).HandleAsync(new ChooseNewTimeCommand(null, slot.Id, new TimeRange(later, later.AddHours(1)), _renter), default));

        Assert.Equal("schedule.no_lease_for_hall", ex.Message);
    }

    [Fact]
    public async Task NobodyElse_ChoosesTheNewTimeOfAMovedRentedClass()
    {
        var (slot, hall) = await MovedRentedClassAsync();
        var later = Start.AddDays(7);
        Lease(hall.Id, later.AddHours(-1), later.AddHours(3));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Choose().HandleAsync(new ChooseNewTimeCommand(null, slot.Id, new TimeRange(later, later.AddHours(1)), PlatformActorId.New()), default));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task TheSuggestionForAMovedRentedClass_IsFreeOnlyWhenTheRentalCoversIt(bool covered, bool free)
    {
        var (slot, hall) = await MovedRentedClassAsync();
        var suggested = Start.AddDays(7);                                       // a week on, the same time
        if (covered)
            Lease(hall.Id, suggested.AddHours(-1), suggested.AddHours(3));

        var suggestion = await Suggest().HandleAsync(new Modules.Scheduling.Application.Queries.SuggestNewTimeQuery(null, slot.Id, Start.AddDays(1), _renter), default);

        Assert.Equal(suggested, suggestion.StartUtc);
        Assert.Equal(free, suggestion.Free);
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
