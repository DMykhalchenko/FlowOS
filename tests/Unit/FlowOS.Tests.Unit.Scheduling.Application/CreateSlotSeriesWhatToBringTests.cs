// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7476 — the text is copied into every occurrence of a series, a drafted one included.
public sealed class CreateSlotSeriesWhatToBringTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EveryOccurrenceOfASeries_CarriesTheText()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var tenant = TenantId.New();
        var hall = Hall.Create(tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateSlotSeriesHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());

        var created = await handler.HandleAsync(
            new CreateSlotSeriesCommand(tenant, "Hatha", Start, Start.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3, HallId: hall.Id, WhatToBring: " a mat "),
            CancellationToken.None);

        Assert.Equal(3, created.Count);
        foreach (var dto in created)
            Assert.Equal("a mat", (await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None))!.WhatToBring);
    }

    [Fact]
    public async Task EveryOccurrenceOfADraftedSeries_CarriesTheText()
    {
        var slots = new FakeScheduleSlotRepository();
        var teacher = PlatformActorId.New();

        var ids = await new CreateSlotSeriesDraftHandler(slots, new FakeHallRepository()).HandleAsync(
            new CreateSlotSeriesDraftCommand(null, "Серія", teacher, Start, Start.AddHours(1), RecurrenceFrequency.Weekly, null, 3, WhatToBring: "a mat"),
            CancellationToken.None);

        Assert.Equal(3, ids.Count);
        foreach (var id in ids)
            Assert.Equal("a mat", (await slots.FindByIdAsync(id, CancellationToken.None))!.WhatToBring);
    }
}
