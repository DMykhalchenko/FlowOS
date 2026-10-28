// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #5357 — CreateSlotSeriesCommand had NO CreatedByActorId at all, so a practitioner's recurring class
// under an accepted host-lease was unconditionally studio-owned even after the single-slot path (#4626)
// learned to resolve it. Same rule as LeasedHostSlotOwnershipTests, applied to the series path: one
// resolution, at creation time, shared by every generated occurrence.
public sealed class LeasedHostSeriesOwnershipTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    private static async Task<(FakeScheduleSlotRepository Repo, FakeHallRepository Halls, HallId HallId)> SeedAsync()
    {
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Default Studio Space", 100);
        await halls.AddAsync(hall, CancellationToken.None);
        return (new FakeScheduleSlotRepository(), halls, hall.Id);
    }

    private static LeasedHostGrant Grant(HallId? hallId, DateTimeOffset from, DateTimeOffset to) =>
        LeasedHostGrant.Project(Guid.NewGuid(), Tenant, Teacher, hallId, rateKopecks: 50_000, from, to, DateTimeOffset.UtcNow);

    private static async Task<IReadOnlyList<ScheduleSlot>> CreateSeriesAsync(
        FakeScheduleSlotRepository repo,
        FakeHallRepository halls,
        FakeLeasedHostGrantRepository grants,
        PlatformActorId? actorId,
        int occurrenceCount = 3)
    {
        var handler = new CreateSlotSeriesHandler(repo, halls, new FakeDisciplineTaxonomyReader(), grants);
        var dtos = await handler.HandleAsync(
            new CreateSlotSeriesCommand(
                Tenant, "Morning Flow", Start, End, 10, RecurrenceFrequency.Weekly, "Hatha",
                OccurrenceCount: occurrenceCount, CreatedByActorId: actorId),
            CancellationToken.None);

        var slots = new List<ScheduleSlot>();
        foreach (var dto in dtos)
            slots.Add(await repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None)
                ?? throw new InvalidOperationException("slot not persisted"));
        return slots;
    }

    [Fact]
    public async Task APractitionerWithALiveGrant_OwnsEveryOccurrenceInTheSeries()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(hallId, Start.AddDays(-1), Start.AddDays(60)));

        var slots = await CreateSeriesAsync(repo, halls, grants, Teacher);

        Assert.Equal(3, slots.Count);
        Assert.All(slots, slot => Assert.Equal(SlotOwner.Practitioner(Teacher), slot.Owner));
    }

    [Fact]
    public async Task AnActorWithNoGrant_LeavesTheWholeSeriesWithTheStudio()
    {
        var (repo, halls, _) = await SeedAsync();

        var slots = await CreateSeriesAsync(repo, halls, new FakeLeasedHostGrantRepository(), Teacher);

        Assert.All(slots, slot => Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner));
    }

    [Fact]
    public async Task NoActorAtAll_LeavesTheWholeSeriesWithTheStudio()
    {
        var (repo, halls, hallId) = await SeedAsync();
        var grants = new FakeLeasedHostGrantRepository();
        grants.Add(Grant(hallId, Start.AddDays(-1), Start.AddDays(60)));

        var slots = await CreateSeriesAsync(repo, halls, grants, actorId: null);

        Assert.All(slots, slot => Assert.Equal(SlotOwner.Studio(Tenant), slot.Owner));
    }

    // #6480/DEC-109 — the venue-less counterpart of #5357: no tenant means no grant to look up at all,
    // so CreatedByActorId is the sole and required source of ownership. Mirrors
    // LeasedHostSlotOwnershipTests' single-slot venue-less coverage, extended to every occurrence.
    [Fact]
    public async Task NoTenant_WithActor_OwnsEveryOccurrenceByThePractitioner()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateSlotSeriesHandler(
            repo, new FakeHallRepository(), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var dtos = await handler.HandleAsync(
            new CreateSlotSeriesCommand(
                TenantId: null, "Park Flow", Start, End, 10, RecurrenceFrequency.Weekly, "Hatha",
                OccurrenceCount: 3, CreatedByActorId: Teacher, Location: "Park"),
            CancellationToken.None);

        var slots = new List<ScheduleSlot>();
        foreach (var dto in dtos)
            slots.Add(await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None)
                ?? throw new InvalidOperationException("slot not persisted"));

        Assert.Equal(3, slots.Count);
        Assert.All(slots, slot =>
        {
            Assert.Null(slot.TenantId);
            Assert.Null(slot.HallId);
            Assert.Equal(SlotOwner.Practitioner(Teacher), slot.Owner);
        });
    }

    [Fact]
    public async Task NoTenant_WithNoActor_Refuses()
    {
        var handler = new CreateSlotSeriesHandler(
            new FakeScheduleSlotRepository(), new FakeHallRepository(), new FakeDisciplineTaxonomyReader(),
            new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateSlotSeriesCommand(
                TenantId: null, "Park Flow", Start, End, 10, RecurrenceFrequency.Weekly, "Hatha",
                OccurrenceCount: 3, CreatedByActorId: null),
            CancellationToken.None));

        Assert.Equal("schedule.slot_owner_required", ex.Message);
    }

    // INV-SCH-005's "hall implies tenant": naming a hall with no tenant that owns it is meaningless.
    [Fact]
    public async Task NoTenant_WithHallNamed_Refuses()
    {
        var handler = new CreateSlotSeriesHandler(
            new FakeScheduleSlotRepository(), new FakeHallRepository(), new FakeDisciplineTaxonomyReader(),
            new FakeLeasedHostGrantRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateSlotSeriesCommand(
                TenantId: null, "Park Flow", Start, End, 10, RecurrenceFrequency.Weekly, "Hatha",
                OccurrenceCount: 3, CreatedByActorId: Teacher, HallId: new HallId(Guid.NewGuid())),
            CancellationToken.None));

        Assert.Equal("schedule.hall_requires_tenant", ex.Message);
    }
}
