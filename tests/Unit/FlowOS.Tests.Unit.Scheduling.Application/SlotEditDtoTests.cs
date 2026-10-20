// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class SlotEditDtoTests
{
    private const string Room = "https://zoom.us/j/123456789";
    private static readonly DateTimeOffset Start = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot SlotOf(ClassFormat format) => ScheduleSlot.CreateHistoricalFixture(
        TenantId.New(), "Morning Hatha", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", format == ClassFormat.Online ? null : HallId.New(),
        format: format, meetingLink: format == ClassFormat.Online ? Room : null);

    [Theory]
    [InlineData(ClassFormat.InPerson)]
    [InlineData(ClassFormat.Online)]
    public void From_CarriesTheClassFormat(ClassFormat format) => Assert.Equal(format, SlotEditDto.From(SlotOf(format)).Format);

    [Fact]
    public void From_AnOnlineClass_NeverPutsTheMeetingLinkIntoTheDto()
    {
        var dto = SlotEditDto.From(SlotOf(ClassFormat.Online));

        Assert.DoesNotContain("zoom.us", dto.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
