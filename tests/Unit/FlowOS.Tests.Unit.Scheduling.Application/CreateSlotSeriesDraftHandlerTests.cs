// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #8531 — a wizard draft of a repeating class keeps the repeat: one lenient draft per occurrence, sharing a recurrence group.
public sealed class CreateSlotSeriesDraftHandlerTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 15, 0, 0, TimeSpan.Zero);

    private readonly FakeScheduleSlotRepository _slots = new();

    private Task<IReadOnlyList<ScheduleSlotId>> SaveAsync(
        int? count = 4, DateTimeOffset? until = null, string? discipline = null, TenantId? tenant = null, RecurrenceFrequency frequency = RecurrenceFrequency.Weekly)
        => new CreateSlotSeriesDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
            new CreateSlotSeriesDraftCommand(
                tenant, "Серія", tenant is null ? Teacher : null, Start, Start.AddHours(1), frequency, until, count, Discipline: discipline),
            CancellationToken.None);

    [Fact]
    public async Task ADraftOfASeries_IsOneDraftPerOccurrence_SharingOneGroup()
    {
        var ids = await SaveAsync(count: 4);

        var drafts = new List<ScheduleSlot>();
        foreach (var id in ids)
            drafts.Add((await _slots.FindByIdAsync(id, CancellationToken.None))!);

        Assert.Equal(4, drafts.Count);
        Assert.All(drafts, d => Assert.Equal(ScheduleSlotStatus.Draft, d.Status));
        Assert.All(drafts, d => Assert.Equal(ScheduleEventType.Series, d.EventType));
        Assert.Single(drafts.Select(d => d.RecurrenceGroupId).Distinct());
        Assert.NotNull(drafts[0].RecurrenceGroupId);
        Assert.Equal(Start.AddDays(21), drafts[3].TimeRange!.Value.StartUtc);
    }

    // D52-G1 (#9684) — the wizard's draft keeps the PICKED days: one draft per start, in order, sharing one group; the rule is not read.
    [Fact]
    public async Task APickedDaysDraft_IsOneDraftPerPickedStart_EarliestFirst_AndTheRuleIsNotRead()
    {
        var picked = new[] { Start.AddDays(9), Start, Start.AddDays(2) };

        var ids = await new CreateSlotSeriesDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
            new CreateSlotSeriesDraftCommand(null, "Серія", Teacher, Start, Start.AddHours(1), (RecurrenceFrequency)99, OccurrenceCount: 0, ExplicitStartsUtc: picked),
            CancellationToken.None);

        var drafts = new List<ScheduleSlot>();
        foreach (var id in ids)
            drafts.Add((await _slots.FindByIdAsync(id, CancellationToken.None))!);

        Assert.Equal(picked.OrderBy(p => p), drafts.Select(d => d.TimeRange!.Value.StartUtc));
        Assert.All(drafts, d => Assert.Equal(ScheduleSlotStatus.Draft, d.Status));
        Assert.All(drafts, d => Assert.Equal(TimeSpan.FromHours(1), d.TimeRange!.Value.EndUtc - d.TimeRange!.Value.StartUtc));
        Assert.Single(drafts.Select(d => d.RecurrenceGroupId).Distinct());
    }

    [Fact]
    public async Task APickedDaysDraft_RefusesNoDays_AndTheSameDayTwice()
    {
        var handler = new CreateSlotSeriesDraftHandler(_slots, new FakeHallRepository());

        var none = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateSlotSeriesDraftCommand(null, "Серія", Teacher, Start, Start.AddHours(1), RecurrenceFrequency.Weekly, ExplicitStartsUtc: []), CancellationToken.None));
        var twice = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateSlotSeriesDraftCommand(null, "Серія", Teacher, Start, Start.AddHours(1), RecurrenceFrequency.Weekly, ExplicitStartsUtc: [Start, Start.AddHours(1)]), CancellationToken.None));

        Assert.Equal("schedule.recurrence_dates_required", none.Message);
        Assert.Equal("schedule.recurrence_dates_duplicate", twice.Message);
    }

    [Fact]
    public async Task ADraftOfASeries_MayLackTheDiscipline()
    {
        var ids = await SaveAsync(discipline: null);

        var first = (await _slots.FindByIdAsync(ids[0], CancellationToken.None))!;
        Assert.Null(first.Discipline);
    }

    [Fact]
    public async Task ADraftOfASeries_EndingByDate_StopsAtTheDate()
    {
        var ids = await SaveAsync(count: null, until: Start.AddDays(15));

        Assert.Equal(3, ids.Count);
    }

    [Fact]
    public async Task ADraftOfASeries_WithNoEnd_IsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(count: null, until: null));
        Assert.Equal("schedule.recurrence_end_required", ex.Message);
    }

    [Fact]
    public async Task ADraftOfASeries_TooLong_IsRefused()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => SaveAsync(count: CreateSlotSeriesHandler.MaxOccurrences + 1));
    }

    [Fact]
    public async Task ADraftOfASeries_WithNoOwner_IsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreateSlotSeriesDraftHandler(_slots, new FakeHallRepository()).HandleAsync(
            new CreateSlotSeriesDraftCommand(null, "Серія", null, Start, Start.AddHours(1), RecurrenceFrequency.Weekly, OccurrenceCount: 2),
            CancellationToken.None));
        Assert.Equal("schedule.slot_owner_required", ex.Message);
    }
}
