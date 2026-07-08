using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// §4a two-up numeric row: places two FlowFields side by side (split by a vertical hairline in CSS).
public sealed class FlowFieldRowTests : FlowOSTestContext
{
    [Fact]
    public void RendersTwoUpWrapper_AroundItsFields()
    {
        var cut = Render<FlowFieldRow>(p => p
            .Add(c => c.ChildContent, (RenderFragment)(b =>
            {
                b.OpenComponent<FlowField>(0);
                b.AddAttribute(1, nameof(FlowField.Label), "Початок");
                b.CloseComponent();
                b.OpenComponent<FlowField>(2);
                b.AddAttribute(3, nameof(FlowField.Label), "Кінець");
                b.CloseComponent();
            })));

        Assert.Single(cut.FindAll(".flow-field-two"));
        Assert.Equal(2, cut.FindAll(".flow-field-two .flow-field").Count);
    }

    // #2197 — the canon two-up also pairs FlowLineField line-rows (Ціна/На складі, OrderId/Amount); the
    // wrapper must place two .lf children so the CSS divider law (extended to .lf) applies to them.
    [Fact]
    public void RendersTwoUpWrapper_AroundLineFields()
    {
        var cut = Render<FlowFieldRow>(p => p
            .Add(c => c.ChildContent, (RenderFragment)(b =>
            {
                b.OpenComponent<FlowLineField>(0);
                b.AddAttribute(1, nameof(FlowLineField.Label), "Ціна");
                b.CloseComponent();
                b.OpenComponent<FlowLineField>(2);
                b.AddAttribute(3, nameof(FlowLineField.Label), "На складі");
                b.CloseComponent();
            })));

        Assert.Single(cut.FindAll(".flow-field-two"));
        Assert.Equal(2, cut.FindAll(".flow-field-two .lf").Count);
    }
}
