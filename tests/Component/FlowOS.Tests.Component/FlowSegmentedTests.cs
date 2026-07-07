using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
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
}
