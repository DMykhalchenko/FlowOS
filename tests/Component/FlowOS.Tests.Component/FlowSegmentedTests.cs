using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Xunit;

namespace FlowOS.Tests.Component;

// §4a shared primitive: the Filled variant renders the form segmented toggle (selected = --take-lo bg
// + --take border/text). The default variant keeps the §2 moving-underline behaviour.
public sealed class FlowSegmentedTests : FlowOSTestContext
{
    [Fact]
    public void Filled_MarksSelectedOption_AndUsesFilledContainer()
    {
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["Без акаунту", "Запросити як учня"])
            .Add(c => c.ActiveIndex, 0)
            .Add(c => c.Filled, true));

        Assert.NotEmpty(cut.FindAll(".seg.seg-filled"));
        Assert.Empty(cut.FindAll(".seg-line"));                 // no moving line in the filled variant
        var buttons = cut.FindAll(".seg-item");
        Assert.Contains("seg-on", buttons[0].ClassList);
        Assert.DoesNotContain("seg-on", buttons[1].ClassList);
    }

    // §4a form primitive (#2197): an optional field label lets a segmented sit in a flat line-field form
    // (Product «Статус», Membership «Тип») without a per-page external-label wrapper.
    [Fact]
    public void Label_RendersFieldEyebrow_AboveControl()
    {
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Label, "Статус")
            .Add(c => c.Items, ["В продажу", "Прихований"])
            .Add(c => c.ActiveIndex, 0)
            .Add(c => c.Filled, true));

        var label = cut.Find(".seg-label");
        Assert.Equal("Статус", label.TextContent.Trim());
    }

    [Fact]
    public void NoLabel_RendersNoEyebrow()
    {
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["За кількістю", "Безліміт"])
            .Add(c => c.ActiveIndex, 0)
            .Add(c => c.Filled, true));

        Assert.Empty(cut.FindAll(".seg-label"));
    }

    [Fact]
    public void ClickingOption_RaisesActiveIndexChanged()
    {
        var changed = -1;
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["За кількістю", "Безліміт"])
            .Add(c => c.ActiveIndex, 0)
            .Add(c => c.Filled, true)
            .Add(c => c.ActiveIndexChanged, EventCallback.Factory.Create<int>(this, i => changed = i)));

        cut.FindAll(".seg-item")[1].Click();

        Assert.Equal(1, changed);
    }

    [Fact]
    public void LockedOption_IsDisabled_CannotBeSelected_AndShowsHint()
    {
        var changed = -1;
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["Без акаунту", "Запросити як учня"])
            .Add(c => c.ActiveIndex, 0)
            .Add(c => c.Filled, true)
            .Add(c => c.LockedIndex, 1)
            .Add(c => c.LockedHint, "незабаром")
            .Add(c => c.ActiveIndexChanged, EventCallback.Factory.Create<int>(this, i => changed = i)));

        var buttons = cut.FindAll(".seg-item");
        Assert.Contains("seg-locked", buttons[1].ClassList);
        Assert.True(buttons[1].HasAttribute("disabled"));
        Assert.Contains("незабаром", cut.Find(".seg-soon").TextContent);

        buttons[1].Click();

        Assert.Equal(-1, changed);                              // locked option never raises a change
        Assert.Contains("seg-on", cut.FindAll(".seg-item")[0].ClassList);
        Assert.DoesNotContain("seg-on", cut.FindAll(".seg-item")[1].ClassList);
    }

    // D52-K10: the arrows choose the neighbouring segment (wrapping, skipping a locked one); one tab stop for the group, on the chosen segment.
    [Fact]
    public async Task ArrowKeys_ChooseTheNeighbour_AndTheGroupHasOneTabStop()
    {
        JSInterop.SetupVoid("flowSegmentedFocus", _ => true);
        var chosen = -1;
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["Список", "Тиждень", "Місяць"])
            .Add(c => c.ActiveIndex, 1)
            .Add(c => c.ActiveIndexChanged, EventCallback.Factory.Create<int>(this, i => chosen = i)));

        var items = cut.FindAll(".seg-item");
        Assert.Equal("-1,0,-1", string.Join(",", items.Select(b => b.GetAttribute("tabindex"))));

        await cut.Find(".seg").KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Equal(2, chosen);

        await cut.Find(".seg").KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });
        Assert.Equal(0, chosen);   // wraps
    }

    [Fact]
    public async Task ArrowKeys_SkipALockedSegment()
    {
        JSInterop.SetupVoid("flowSegmentedFocus", _ => true);
        var chosen = -1;
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["A", "B", "C"])
            .Add(c => c.ActiveIndex, 0)
            .Add(c => c.LockedIndex, 1)
            .Add(c => c.ActiveIndexChanged, EventCallback.Factory.Create<int>(this, i => chosen = i)));

        await cut.Find(".seg").KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Equal(2, chosen);
    }

    [Fact]
    public void Tabs_CarryTheTabsMark_AndKeepTheUnderline()
    {
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["Від учнів", "Оренда"])
            .Add(c => c.ActiveIndex, 1)
            .Add(c => c.Tabs, true));

        Assert.NotEmpty(cut.FindAll(".seg.seg-tabs"));
        Assert.NotEmpty(cut.FindAll(".seg-line"));              // the underline of the board RentLedger is drawn
        Assert.Equal("true", cut.FindAll(".seg-item")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public void ViewSwitch_IsNotTabs()
    {
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["Тиждень", "Місяць"])
            .Add(c => c.ActiveIndex, 0));

        Assert.Empty(cut.FindAll(".seg.seg-tabs"));
    }

    // #10385 — a count travels beside its label, not inside it: one text part with the label, the count in its own span (the CSS hides it on a phone), and the width copy carries it for a wide screen.
    [Fact]
    public void Counts_AreDrawnBesideTheirLabels_AsOwnSpans_AndANullOrEmptyEntryDrawsNone()
    {
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["Усі", "Викладачі", "Простори"])
            .Add(c => c.Counts, [null, "30", ""])
            .Add(c => c.ActiveIndex, 0));

        var items = cut.FindAll(".seg-item");
        Assert.Empty(items[0].QuerySelectorAll(".seg-count"));
        Assert.Equal(" 30", items[1].QuerySelector(".seg-count")!.TextContent);
        Assert.Equal(" 30", items[1].GetAttribute("data-count"));
        Assert.Equal("Викладачі", items[1].GetAttribute("data-text"));
        Assert.Empty(items[2].QuerySelectorAll(".seg-count"));
        Assert.Equal("Викладачі 30", items[1].TextContent.Trim());
    }

    // #10923 — the pill is placed from the chosen cell as measured: the view switch asks the script to measure it after every render.
    [Fact]
    public void TheViewSwitch_AsksForTheChosenCellToBeMeasured_TheFormToggleDoesNot()
    {
        var cut = Render<FlowSegmented>(p => p.Add(c => c.Items, new[] { "A", "B", "C" }).Add(c => c.ActiveIndex, 1));
        Assert.Single(JSInterop.Invocations["flowSegmentedPlace"]);

        var filled = Render<FlowSegmented>(p => p.Add(c => c.Items, new[] { "A", "B" }).Add(c => c.ActiveIndex, 0).Add(c => c.Filled, true));
        Assert.Single(JSInterop.Invocations["flowSegmentedPlace"]); // still the first one only
    }

    // #12177 — prod 2026-12-04: a browser without window.flowSegmentedPlace ended the visitor's circuit. The placement and the focus are cosmetic,
    // so their failure leaves the control working: it renders, the arrows still choose, and the focus is still asked for after the place failed.
    [Fact]
    public async Task AFailedPlacementOrFocus_LeavesTheControlWorking()
    {
        JSInterop.SetupVoid("flowSegmentedPlace", _ => true).SetException(new JSException("The value 'flowSegmentedPlace' is not a function."));
        JSInterop.SetupVoid("flowSegmentedFocus", _ => true).SetException(new JSException("The value 'flowSegmentedFocus' is not a function."));
        var chosen = -1;
        var cut = Render<FlowSegmented>(p => p
            .Add(c => c.Items, ["Список", "Тиждень", "Місяць"])
            .Add(c => c.ActiveIndex, 1)
            .Add(c => c.ActiveIndexChanged, EventCallback.Factory.Create<int>(this, i => chosen = i)));

        await cut.Find(".seg").KeyDownAsync(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });

        Assert.Equal(2, chosen);
        Assert.Contains("seg-on", cut.FindAll(".seg-item")[2].ClassList);
        Assert.NotEmpty(JSInterop.Invocations["flowSegmentedFocus"]);
    }
}
