// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7669 — a draft and a series carry the class's parts too, not only a class made whole.
public sealed class SlotPartsDraftAndSeriesHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddMinutes(90);

    private static async Task<(FakeScheduleSlotRepository Repo, FakeHallRepository Halls, FakeStudioInstructorRepository Roster, StudioInstructor Leader)> SeedAsync()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Tenant, "Default Studio Space", 100), CancellationToken.None);
        var roster = new FakeStudioInstructorRepository();
        var leader = StudioInstructor.Create(Tenant, "Марія");
        await roster.AddAsync(leader, CancellationToken.None);
        return (new FakeScheduleSlotRepository(), halls, roster, leader);
    }

    private static SlotPartInput[] Two(StudioInstructorId leader) => [new("yoga", leader, 60), new("breathwork", null, 30)];

    [Fact]
    public async Task ADraft_KeepsItsParts()
    {
        var f = await SeedAsync();
        var handler = new CreateScheduleSlotDraftHandler(f.Repo, f.Halls, new FakeDisciplineTaxonomyReader(), f.Roster);

        var id = await handler.HandleAsync(
            new CreateScheduleSlotDraftCommand(Tenant, "Практика", StartUtc: Start, EndUtc: End, Discipline: "yoga", InstructorId: f.Leader.Id, Parts: Two(f.Leader.Id)),
            CancellationToken.None);

        var slot = await f.Repo.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal([("yoga", 60), ("breathwork", 30)], slot!.Parts.Select(p => (p.Discipline, p.Minutes)));
    }

    [Fact]
    public async Task ADraftWithPartsAndNoTime_IsRefused()
    {
        var f = await SeedAsync();
        var handler = new CreateScheduleSlotDraftHandler(f.Repo, f.Halls, new FakeDisciplineTaxonomyReader(), f.Roster);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateScheduleSlotDraftCommand(Tenant, "Практика", Discipline: "yoga", InstructorId: f.Leader.Id, Parts: Two(f.Leader.Id)),
            CancellationToken.None));

        Assert.Equal("schedule.slot_invalid_time_range", refusal.Message);
    }

    [Fact]
    public async Task EveryDraftOfASeries_KeepsTheParts()
    {
        var f = await SeedAsync();
        var handler = new CreateSlotSeriesDraftHandler(f.Repo, f.Halls, taxonomy: new FakeDisciplineTaxonomyReader(), roster: f.Roster);

        var ids = await handler.HandleAsync(
            new CreateSlotSeriesDraftCommand(Tenant, "Практика", null, Start, End, RecurrenceFrequency.Weekly, OccurrenceCount: 2,
                Discipline: "yoga", InstructorId: f.Leader.Id, Parts: Two(f.Leader.Id)),
            CancellationToken.None);

        foreach (var id in ids)
            Assert.Equal(2, (await f.Repo.FindAsync(id, Tenant, CancellationToken.None))!.Parts.Count);
    }

    [Fact]
    public async Task EveryClassOfASeries_KeepsTheParts()
    {
        var f = await SeedAsync();
        var handler = new CreateSlotSeriesHandler(f.Repo, f.Halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), roster: f.Roster);

        await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, "Практика", Start, End, 10, RecurrenceFrequency.Weekly, "yoga", OccurrenceCount: 2,
                InstructorId: f.Leader.Id, Parts: Two(f.Leader.Id)),
            CancellationToken.None);

        var slots = await f.Repo.GetByTenantAsync(Tenant, 0, 10, CancellationToken.None);
        Assert.Equal(2, slots.Count);
        Assert.All(slots, s => Assert.Equal(["yoga", "breathwork"], s.Parts.Select(p => p.Discipline)));
    }
}
