using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12147 (owner 2026-12-05) — the calendar has no «Запропонувати» entry; its day panel offers discovery only.
public sealed class CalendarDayAssistTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 9, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 9, 15);

    public CalendarDayAssistTests()
    {
        Services.AddSingleton<TimeProvider>(new FixedClock(Now));
        Services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(Now)));
    }

    [Fact]
    public async Task StudentDayPanel_OffersOnlyFind()
    {
        var cut = await OpenDayAsync(CalendarRole.Consumer, Today);

        Assert.Single(cut.FindAll(".fcal-panel .asr"));
    }

    [Fact]
    public async Task StudentOnAPastDay_IsOfferedNoAssistRow()
    {
        var cut = await OpenDayAsync(CalendarRole.Consumer, Today.AddDays(-1));

        Assert.Empty(cut.FindAll(".fcal-panel .asr"));
    }

    // Opens the day-panel on `day` (the grid always shows the studio's current month: September 2026).
    private async Task<IRenderedComponent<FlowCalendar<IEventFeedItem>>> OpenDayAsync(CalendarRole role, DateOnly day)
    {
        var cut = Render<FlowCalendar<IEventFeedItem>>(p => p
            .Add(c => c.Mode, CalendarMode.Month)
            .Add(c => c.Role, role)
            .Add(c => c.LoadItems, (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])));

        await cut.WaitForStateAsync(() => cut.FindAll(".fcal-cell").Count > 0);
        await cut.Find($"[aria-label='{day.Day} {MonthName(day)}']").ClickAsync(new());
        return cut;
    }

    private static string MonthName(DateOnly d) => d.ToString("d MMMM").Split(' ')[1];
}
