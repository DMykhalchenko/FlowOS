// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D52-E6 / #7669 — an edit of a class carries its parts, and the class's length changes only together with them.
public sealed class UpdateScheduleSlotPartsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private sealed record Fixture(
        FakeScheduleSlotRepository Repo, StudioInstructor Leader, ScheduleSlotId Slot, UpdateScheduleSlotHandler Handler);

    private static async Task<Fixture> SeedAsync()
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Tenant, "Default Studio Space", 100), CancellationToken.None);
        var roster = new FakeStudioInstructorRepository();
        var leader = StudioInstructor.Create(Tenant, "Марія");
        await roster.AddAsync(leader, CancellationToken.None);
        var repo = new FakeScheduleSlotRepository();
        var taxonomy = new FakeDisciplineTaxonomyReader();
        var create = new CreateScheduleSlotHandler(repo, halls, taxonomy, new FakeLeasedHostGrantRepository(), roster: roster);
        var dto = await create.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Практика", Start, Start.AddMinutes(90), 10, "yoga", InstructorId: leader.Id,
                Parts: [new SlotPartInput("yoga", leader.Id, 60), new SlotPartInput("breathwork", null, 30)]),
            CancellationToken.None);
        var update = new UpdateScheduleSlotHandler(repo, halls, roster, new FakePractitionerAvailabilityRepository(), taxonomy);
        return new Fixture(repo, leader, new ScheduleSlotId(dto.Id), update);
    }

    private static UpdateScheduleSlotCommand Edit(Fixture f, int minutes, string discipline, params SlotPartInput[] parts) =>
        new(Tenant, f.Slot, "Практика", Start, Start.AddMinutes(minutes), 10, discipline, Parts: parts.Length == 0 ? null : parts);

    private static async Task<ScheduleSlot> SlotAsync(Fixture f) => (await f.Repo.FindAsync(f.Slot, Tenant, CancellationToken.None))!;

    [Fact]
    public async Task NewPartsAndTheNewLength_AreSavedTogether()
    {
        var f = await SeedAsync();

        await f.Handler.HandleAsync(
            Edit(f, 120, "meditation", new SlotPartInput("meditation", f.Leader.Id, 30), new SlotPartInput("yoga", null, 90)), CancellationToken.None);

        var slot = await SlotAsync(f);
        Assert.Equal([("meditation", 30), ("yoga", 90)], slot.Parts.Select(p => (p.Discipline, p.Minutes)));
        Assert.Equal("meditation", slot.Discipline);
        Assert.Equal(TimeSpan.FromMinutes(120), slot.TimeRange!.Value.EndUtc - slot.TimeRange.Value.StartUtc);
    }

    [Fact]
    public async Task ALengthChangeWithoutParts_IsStillRefused()
    {
        var f = await SeedAsync();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => f.Handler.HandleAsync(Edit(f, 120, "yoga"), CancellationToken.None));

        Assert.Equal("schedule.parts_edit_unsupported", refusal.Message);
    }

    [Fact]
    public async Task PartsThatDoNotAddUp_AreRefused_AndTheClassIsLeftAsItWas()
    {
        var f = await SeedAsync();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => f.Handler.HandleAsync(Edit(f, 90, "yoga", new SlotPartInput("yoga", f.Leader.Id, 45)), CancellationToken.None));

        Assert.Equal("schedule.parts_duration_mismatch", refusal.Message);
        Assert.Equal(2, (await SlotAsync(f)).Parts.Count);
    }

    [Fact]
    public async Task AFirstPartThatIsNotTheClasssDiscipline_IsRefused()
    {
        var f = await SeedAsync();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => f.Handler.HandleAsync(Edit(f, 90, "yoga", new SlotPartInput("meditation", f.Leader.Id, 90)), CancellationToken.None));

        Assert.Equal("schedule.parts_disagree_with_slot", refusal.Message);
    }

    [Fact]
    public async Task AThirdDiscipline_IsRefused()
    {
        var f = await SeedAsync();

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => f.Handler.HandleAsync(
                Edit(f, 90, "yoga", new SlotPartInput("yoga", f.Leader.Id, 30), new SlotPartInput("meditation", null, 30), new SlotPartInput("breathwork", null, 30)),
                CancellationToken.None));

        Assert.Equal("schedule.too_many_disciplines", refusal.Message);
    }

    [Fact]
    public async Task APartAddedWithoutMovingTheClass_TellsTheCalendar_AndTheSamePartsSentBackTellNobody()
    {
        var f = await SeedAsync();
        (await SlotAsync(f)).ClearDomainEvents();

        await f.Handler.HandleAsync(
            Edit(f, 90, "yoga", new SlotPartInput("yoga", f.Leader.Id, 60), new SlotPartInput("breathwork", null, 30)), CancellationToken.None);
        Assert.DoesNotContain((await SlotAsync(f)).DomainEvents, e => e is ScheduleUpdated);

        await f.Handler.HandleAsync(
            Edit(f, 90, "yoga", new SlotPartInput("yoga", f.Leader.Id, 45), new SlotPartInput("breathwork", null, 45)), CancellationToken.None);
        Assert.Single((await SlotAsync(f)).DomainEvents, e => e is ScheduleUpdated);
    }
}
