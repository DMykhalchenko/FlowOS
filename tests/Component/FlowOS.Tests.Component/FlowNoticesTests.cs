using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D41-L1 (#7752) — what the shell draws for the two notices.
public sealed class FlowNoticesTests : FlowOSTestContext
{
    private ShellNotices Notices => Services.GetRequiredService<ShellNotices>();

    [Fact]
    public void TheRegion_IsAlwaysThere_AndPolite()
    {
        var cut = Render<FlowNotices>();

        var region = cut.Find(".fn-region");
        Assert.Equal("status", region.GetAttribute("role"));
        Assert.Equal("polite", region.GetAttribute("aria-live"));
    }

    [Fact]
    public void AnAnnouncement_ReachesTheRegion()
    {
        var cut = Render<FlowNotices>();

        cut.InvokeAsync(() => Notices.Announce("Class cancelled"));

        Assert.Contains("Class cancelled", cut.Find(".fn-region").TextContent);
    }

    [Fact]
    public void NoToast_DrawsNoToast_ButTheToastRegionIsThere()
    {
        var cut = Render<FlowNotices>();

        Assert.Empty(cut.FindAll(".fn-toast"));
        Assert.Equal("status", cut.Find(".fn-toasts").GetAttribute("role"));
    }

    [Fact]
    public void AToast_IsAStatusWithItsAction()
    {
        var cut = Render<FlowNotices>();

        cut.InvokeAsync(() => Notices.ShowToast("Class removed", "Undo", () => Task.CompletedTask));

        var toast = cut.Find(".fn-toast");
        // The status region was there BEFORE the toast, empty — a region inserted with its text is often not read.
        Assert.Equal("status", cut.Find(".fn-toasts").GetAttribute("role"));
        Assert.Contains("Class removed", toast.TextContent);
        Assert.Equal("Undo", cut.Find(".fn-action").TextContent.Trim());
    }

    [Fact]
    public void AToastWithNoAction_IsJustTheSentence()
    {
        var cut = Render<FlowNotices>();

        cut.InvokeAsync(() => Notices.ShowToast("Created"));

        Assert.Contains("Created", cut.Find(".fn-toast").TextContent);
        Assert.Empty(cut.FindAll(".fn-action"));
    }

    [Fact]
    public void TheAction_RunsTheUndo_AndTheToastGoes()
    {
        var undone = 0;
        var cut = Render<FlowNotices>();
        cut.InvokeAsync(() => Notices.ShowToast("Class removed", "Undo", () => { undone++; return Task.CompletedTask; }));

        cut.Find(".fn-action").Click();

        Assert.Equal(1, undone);
        Assert.Empty(cut.FindAll(".fn-toast"));
    }

    [Fact]
    public void AnUndoThatFails_IsSaid_NotSwallowed()
    {
        var cut = Render<FlowNotices>();
        cut.InvokeAsync(() => Notices.ShowToast("Class removed", "Undo", () => throw new InvalidOperationException("boom")));

        cut.Find(".fn-action").Click();

        Assert.Empty(cut.FindAll(".fn-toast"));
        Assert.Contains("unexpected error", cut.Find(".fn-region").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WhileTheToastHoldsTheFocus_ItsClockStops()
    {
        var time = new ManualTimeProvider();
        Services.AddSingleton<TimeProvider>(time);
        var cut = Render<FlowNotices>();
        cut.InvokeAsync(() => Notices.ShowToast("Class removed", "Undo", () => Task.CompletedTask));

        cut.Find(".fn-toast").FocusIn();
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.NotNull(Notices.Toast);

        cut.Find(".fn-toast").FocusOut();
        time.Advance(TimeSpan.FromSeconds(11));
        Assert.Null(Notices.Toast);
    }
}
