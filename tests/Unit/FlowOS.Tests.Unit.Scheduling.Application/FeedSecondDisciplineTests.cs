// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D49-D8 (#7669): the feed row of a class of two disciplines carries the one other discipline; a class of one carries none.
public sealed class FeedSecondDisciplineTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot Slot(string discipline, params SlotPart[] parts) =>
        ScheduleSlot.Create(Studio, "Клас", new TimeRange(Start, Start.AddMinutes(90)), 10, discipline, null, null, location: "Hall", parts: parts.Length == 0 ? null : parts);

    private static async Task<FeedSlotDto> RowAsync(ScheduleSlot slot)
    {
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(slot, CancellationToken.None);
        var rows = await new GetSlotsByIdsQueryHandler(repo).HandleAsync(new GetSlotsByIdsQuery(Studio, [slot.Id.Value]), CancellationToken.None);
        return Assert.Single(rows);
    }

    [Fact]
    public async Task AClassOfTwoParts_CarriesTheOtherDiscipline()
    {
        var row = await RowAsync(Slot("yoga", new SlotPart(0, "yoga", null, 60), new SlotPart(1, "sound healing", null, 30)));

        Assert.Equal("yoga", row.Discipline);
        Assert.Equal("sound healing", row.SecondDiscipline);
    }

    [Fact]
    public async Task AClassOfOne_AndAClassOfTwoPartsOfOneDiscipline_CarryNone()
    {
        Assert.Null((await RowAsync(Slot("yoga"))).SecondDiscipline);
        Assert.Null((await RowAsync(Slot("yoga", new SlotPart(0, "yoga", null, 60), new SlotPart(1, "YOGA", null, 30)))).SecondDiscipline);
    }
}
