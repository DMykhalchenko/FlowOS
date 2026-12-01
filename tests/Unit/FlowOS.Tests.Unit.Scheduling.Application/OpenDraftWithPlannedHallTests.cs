// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #11695 — «Чернетка» in a rented hall remembers the hall; opening the class takes it, and the lease is asked again at that moment.
public sealed class OpenDraftWithPlannedHallTests
{
    private static readonly DateTimeOffset Start = new(2099, 5, 4, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeHallRepository _halls = new();
    private readonly FakeLeasedHostGrantRepository _grants = new();

    private async Task<(ScheduleSlot Draft, Hall Hall)> SavedDraftAsync(int capacity = 8)
    {
        var hall = Hall.Create(_studio, "Камерний зал", 12);
        await _halls.AddAsync(hall, default);
        var id = await new CreateScheduleSlotDraftHandler(_slots, _halls).HandleAsync(
            new CreateScheduleSlotDraftCommand(
                null, "Pop-up", _teacher, Start, Start.AddHours(1), capacity, "Hatha", RentedHall: new PlannedLeasedHall(_studio, hall.Id)),
            default);
        return ((await _slots.FindByIdAsync(id, default))!, hall);
    }

    private void Lease(HallId hall, DateTimeOffset from, DateTimeOffset to) =>
        _grants.Add(LeasedHostGrant.Project(Guid.NewGuid(), _studio, _teacher, hall, 0, from, to, Start.AddDays(-10)));

    private Task OpenAsync(ScheduleSlot draft) =>
        new OpenSlotForBookingHandler(_slots, _halls, new FakeDisciplineTaxonomyReader(), leases: _grants)
            .HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, _teacher), default);

    [Fact]
    public async Task TheSavedDraft_IsNobodysVenueYet()
    {
        var (draft, hall) = await SavedDraftAsync();

        Assert.Null(draft.TenantId);
        Assert.Equal(new PlannedLeasedHall(_studio, hall.Id), draft.PlannedLeasedHall);
    }

    [Fact]
    public async Task OpeningIt_PutsTheClassInTheHall_AndItStaysThePractitioners()
    {
        var (draft, hall) = await SavedDraftAsync();
        Lease(hall.Id, Start.AddHours(-1), Start.AddHours(2));

        await OpenAsync(draft);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
        Assert.Equal(_studio, draft.TenantId);
        Assert.Equal(hall.Id, draft.HallId);
        Assert.Equal(SlotOwner.Practitioner(_teacher), draft.Owner);
    }

    [Fact]
    public async Task WithNoLeaseOverTheClassAnyMore_ItStaysADraft_WithItsPlan()
    {
        var (draft, hall) = await SavedDraftAsync();
        Lease(hall.Id, Start.AddHours(-1), Start.AddMinutes(30));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(draft));

        Assert.Equal("schedule.no_lease_for_hall", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
        Assert.Null(draft.TenantId);
        Assert.NotNull(draft.PlannedLeasedHall);
    }

    // The hall's own limits are judged for the hall the class takes, as for any draft placed in one.
    [Fact]
    public async Task MoreSeatsThanTheHallHolds_IsRefused()
    {
        var (draft, hall) = await SavedDraftAsync(capacity: 20);
        Lease(hall.Id, Start.AddHours(-1), Start.AddHours(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(draft));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public async Task AHandlerWithNoLeaseReader_DoesNotOpenIt()
    {
        var (draft, _) = await SavedDraftAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OpenSlotForBookingHandler(_slots, _halls, new FakeDisciplineTaxonomyReader())
                .HandleAsync(new OpenSlotForBookingCommand(null, draft.Id, _teacher), default));

        Assert.Equal("schedule.no_lease_for_hall", ex.Message);
    }

    [Fact]
    public async Task AHallThatIsNotTheStudios_IsNotRemembered()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateScheduleSlotDraftHandler(_slots, _halls).HandleAsync(
                new CreateScheduleSlotDraftCommand(null, "Pop-up", _teacher, RentedHall: new PlannedLeasedHall(_studio, HallId.New())), default));

        Assert.Equal("schedule.hall_not_found", ex.Message);
    }
}
