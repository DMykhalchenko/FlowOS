// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6740 — the waitlist-join form after the owner review: no title (the row that opens the sheet names the
// act), events offered as list rows rather than a table, and the dock key reads «Записати».
public sealed class JoinWaitlistSheetTests : FlowOSTestContext
{
    private static readonly ScheduleSlotDto Slot = new(
        Guid.NewGuid(), "Vinyasa", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
        12, "Open");

    public JoinWaitlistSheetTests()
    {
        var schedule = Substitute.For<IScheduleAdminClient>();
        schedule.GetSlotsAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ScheduleSlotDto>([Slot], 1, 1, 50));
        Services.AddSingleton(schedule);
        Services.AddSingleton(Substitute.For<ICrmAdminClient>());
        Services.AddSingleton(Substitute.For<IWaitlistClient>());
    }

    private IRenderedComponent<JoinWaitlistSheet> RenderSheet() =>
        Render<JoinWaitlistSheet>(p => p.Add(c => c.TenantId, Guid.NewGuid()));

    [Fact]
    public void RendersNoTitle()
    {
        var cut = RenderSheet();

        Assert.Empty(cut.FindAll("h1"));
        Assert.Empty(cut.FindAll(".jws-hero"));
    }

    [Fact]
    public void Events_AreListRows_NotATable_AndCarryNoHelpLine()
    {
        var cut = RenderSheet();

        cut.WaitForAssertion(() =>
        {
            var row = Assert.Single(cut.FindAll(".flow-slot-picker .fep-result"));
            Assert.Equal("Vinyasa", row.QuerySelector(".fep-result-name")!.TextContent);
        });
        Assert.Empty(cut.FindAll("table"));
        Assert.Empty(cut.FindAll(".flow-field-help"));
    }

    [Fact]
    public void PickingAnEventRow_SelectsIt()
    {
        var cut = RenderSheet();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".flow-slot-picker .fep-result-btn")));

        cut.Find(".flow-slot-picker .fep-result-btn").Click();

        Assert.Contains("Vinyasa", cut.Find(".flow-slot-picker .flow-picker-selected").TextContent);
    }

    [Fact]
    public void DockKey_IsTheShortConfirm_NotTheTriggerRowsLabel()
    {
        RenderSheet();

        var key = Assert.Single(
            Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.Kind == DockKeyKind.Primary);

        Assert.Equal(Services.GetRequiredService<IStringLocalizer<AdminResource>>()["Waitlist.JoinConfirm"].Value, key.Label);
        Assert.NotEqual(Services.GetRequiredService<IStringLocalizer<PublicResource>>()["Feed.WaitlistJoin"].Value, key.Label);
        Assert.False(key.Enabled);
    }
}
