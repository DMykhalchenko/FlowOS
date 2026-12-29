using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// DEC-452, D52-K24 (boards Waiter*): one press asks, the second hands over to the page, and nothing here books.
public sealed class FlowWaiterMascotTests : FlowOSTestContext
{
    private int _actions;
    private int _closes;

    private IRenderedComponent<FlowWaiterMascot> RenderHint(FlowWaiterTone tone = FlowWaiterTone.Playful) =>
        Render<FlowWaiterMascot>(p => p
            .Add(x => x.Tone, tone)
            .Add(x => x.Subject, "Гітара з нуля")
            .Add(x => x.When, "ср 18:00")
            .Add(x => x.OnAction, EventCallback.Factory.Create(this, () => _actions++))
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closes++)));

    private static string Phase(IRenderedComponent<FlowWaiterMascot> cut) => cut.Find("[data-testid=waiter-hint]").GetAttribute("data-phase")!;

    [Fact]
    public void Playful_AsksFirst_AndTheFirstPressOnlyOpensTheAction()
    {
        var cut = RenderHint();
        Assert.Equal("mascot", Phase(cut));
        Assert.Contains("Гітара з нуля", cut.Find(".fwm-sub").TextContent);
        Assert.Empty(cut.FindAll(".fwm-action"));

        cut.Find("[data-testid=waiter-key]").Click();

        Assert.Equal("popped", Phase(cut));
        cut.WaitForAssertion(() => Assert.Equal("actionready", Phase(cut)));
        Assert.Contains("ср 18:00", cut.Find(".fwm-action").TextContent);
        Assert.Equal(0, _actions);
    }

    [Fact]
    public void APressBeforeTheMotionEnds_IsIgnored_AndALaterOneCallsTheAction()
    {
        var cut = RenderHint();
        cut.Find("[data-testid=waiter-key]").Click();
        cut.Find("[data-testid=waiter-key]").Click();
        cut.WaitForAssertion(() => Assert.Equal("actionready", Phase(cut)));
        Assert.Equal(0, _actions);

        cut.WaitForAssertion(() =>
        {
            cut.Find("[data-testid=waiter-key]").Click();
            Assert.Equal(1, _actions);
        });
    }

    [Fact]
    public void Calm_IsTheDefault_HasNoFace_AndNamesTheActionAtOnce()
    {
        Assert.Equal(FlowWaiterTone.Calm, new FlowWaiterMascot().Tone);

        var cut = RenderHint(FlowWaiterTone.Calm);

        Assert.Equal("actionready", Phase(cut));
        Assert.Empty(cut.FindAll(".fwk-body"));
        Assert.Equal("still", cut.Find(".fwk").GetAttribute("data-phase"));
        cut.Find("[data-testid=waiter-key]").Click();
        Assert.Equal(1, _actions);
    }

    [Fact]
    public async Task AShortWait_IsNeverDrawn()
    {
        var cut = RenderHint(FlowWaiterTone.Calm);

        cut.Render(p => p.Add(x => x.Busy, true));
        cut.Render(p => p.Add(x => x.Busy, false));
        await Task.Delay(450);

        Assert.Equal("actionready", Phase(cut));
        Assert.Equal("", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void ALongWait_IsDrawnAndAnnounced_IgnoresAPress_AndHasNoClose()
    {
        var cut = RenderHint(FlowWaiterTone.Calm);

        cut.Render(p => p.Add(x => x.Busy, true));
        Assert.Equal("actionready", Phase(cut));

        cut.WaitForAssertion(() => Assert.Equal("loading", Phase(cut)));
        Assert.Equal("loading", cut.Find(".fwk").GetAttribute("data-phase"));
        Assert.NotEqual("", cut.Find("[role=status]").TextContent);
        Assert.Equal("Гітара з нуля · ср 18:00", cut.Find(".fwm-sub").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=waiter-close]"));
        cut.Find("[data-testid=waiter-key]").Click();
        Assert.Equal(0, _actions);

        cut.Render(p => p.Add(x => x.Busy, false));
        Assert.Equal("actionready", Phase(cut));
    }

    [Fact]
    public void Close_TellsThePageOnce_AndTheHintDoesNotComeBackOnARender()
    {
        var cut = RenderHint();

        cut.Find("[data-testid=waiter-close]").Click();

        Assert.Equal(1, _closes);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=waiter-hint]")));
        cut.Render(p => p.Add(x => x.Shown, true));
        Assert.Empty(cut.FindAll("[data-testid=waiter-hint]"));

        // An alarm that comes and goes does not bring it back.
        cut.Render(p => p.Add(x => x.Shown, false));
        cut.Render(p => p.Add(x => x.Shown, true));
        Assert.Empty(cut.FindAll("[data-testid=waiter-hint]"));
    }

    [Theory]
    [InlineData(FlowWaiterTone.Playful)]
    [InlineData(FlowWaiterTone.Calm)]
    public void TakenDownByThePage_ItLeavesFromAnyState_AndCanBeShownAgain(FlowWaiterTone tone)
    {
        var cut = RenderHint(tone);

        cut.Render(p => p.Add(x => x.Shown, false));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=waiter-hint]")));

        cut.Render(p => p.Add(x => x.Shown, true));
        Assert.Single(cut.FindAll("[data-testid=waiter-hint]"));
        Assert.Equal(0, _closes);
    }

    // The board symbol #flowMark is the one source of the shape: the drops are its path without the two outlines of the ring (D52-K26).
    [Theory]
    [InlineData(FlowWaiterPhase.Loading, FlowWaiterTone.Playful)]
    [InlineData(FlowWaiterPhase.Mascot, FlowWaiterTone.Calm)]
    public void TheDropsOfTheMark_AreTheBrandMarkWithoutItsRing(FlowWaiterPhase phase, FlowWaiterTone tone)
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "FlowOS.sln")))
            root = Directory.GetParent(root)!.FullName;
        var board = File.ReadAllText(Path.Combine(root, "docs", "ui", "redesign", "canvas", "ActualStudent.html"));
        var symbol = Regex.Match(board, "<symbol[^>]*id=\"flowMark\".*?</symbol>", RegexOptions.Singleline).Value;
        var mark = Regex.Match(symbol, " d=\"([^\"]+)\"").Groups[1].Value;

        var cut = Render<FlowWaiterMark>(p => p.Add(x => x.Phase, phase).Add(x => x.Tone, tone));
        var parts = string.Concat(cut.FindAll("path").Select(e => e.GetAttribute("d")));

        string[] ring = [.. SubPaths(mark).Where(s => s.StartsWith("248.5 382.7 ", StringComparison.Ordinal) || s.StartsWith("268.5 379.0 ", StringComparison.Ordinal))];
        Assert.Equal(2, ring.Length);
        Assert.Equal(SubPaths(mark).Except(ring), SubPaths(parts));
    }

    private static string[] SubPaths(string d) =>
        [.. d.Split('M', StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).Order(StringComparer.Ordinal)];
}
