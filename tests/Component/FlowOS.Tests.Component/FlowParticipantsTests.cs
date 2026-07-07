using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// §4a Учасники section: «Учасники · N» label + participant rows (avatar · name · detail · remove) +
// a «Додати …» add-row. Empty → count 0 and only the add-row.
public sealed class FlowParticipantsTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FlowParticipant> Two =
    [
        new("p1", "Олена Кравець", "учень · абонемент 6/8", "water"),
        new("p2", "Дмитро Лис", "учень · разова", "earth"),
    ];

    [Fact]
    public void RendersSectionLabelWithCount_RowsAndAddRow()
    {
        var cut = Render<FlowParticipants>(p => p
            .Add(c => c.Participants, Two)
            .Add(c => c.SectionLabel, "Учасники"));

        Assert.Contains("Учасники · 2", cut.Find(".fp-sec").TextContent);
        Assert.Equal(2, cut.FindAll(".fp-row").Count);
        Assert.Single(cut.FindAll(".fp-add"));
        Assert.Contains("Олена Кравець", cut.Markup);
    }

    [Fact]
    public void Empty_ShowsZeroCount_AndOnlyTheAddRow()
    {
        var cut = Render<FlowParticipants>(p => p
            .Add(c => c.Participants, (IReadOnlyList<FlowParticipant>)[])
            .Add(c => c.SectionLabel, "Учасники"));

        Assert.Contains("Учасники · 0", cut.Find(".fp-sec").TextContent);
        Assert.Empty(cut.FindAll(".fp-row"));
        Assert.Single(cut.FindAll(".fp-add"));
    }

    [Fact]
    public void AddRow_And_Remove_RaiseCallbacks()
    {
        var added = false;
        FlowParticipant? removed = null;

        var cut = Render<FlowParticipants>(p => p
            .Add(c => c.Participants, Two)
            .Add(c => c.OnAdd, EventCallback.Factory.Create(this, () => added = true))
            .Add(c => c.OnRemove, EventCallback.Factory.Create<FlowParticipant>(this, x => removed = x)));

        cut.Find(".fp-add").Click();
        Assert.True(added);

        cut.FindAll(".fp-remove")[0].Click();
        Assert.Equal("p1", removed!.Id);
    }
}
