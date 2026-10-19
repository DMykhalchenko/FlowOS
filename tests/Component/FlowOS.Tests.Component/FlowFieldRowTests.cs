using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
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

    private sealed class TwoFieldModel
    {
        [Required(ErrorMessage = "Left is required")]
        public string? Left { get; set; }
        public string? Right { get; set; }
    }

    [Fact]
    // #7773 — when a line-field in the row is invalid, its error must NOT become a third flex child of
    // .flow-field-two: the row still has exactly two direct children (the two .lf), and the message sits
    // inside its own field, so the second .lf keeps matching :last-child (its padding + divider rules).
    public void AnInvalidLineFieldInARow_KeepsExactlyTwoFlexChildren_WithTheMessageUnderItsField()
    {
        var model = new TwoFieldModel();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => (RenderFragment)(b =>
            {
                b.OpenComponent<DataAnnotationsValidator>(0);
                b.CloseComponent();
                b.OpenComponent<FlowFieldRow>(1);
                b.AddComponentParameter(2, nameof(FlowFieldRow.ChildContent), (RenderFragment)(rb =>
                {
                    rb.OpenComponent<FlowLineField>(0);
                    rb.AddComponentParameter(1, nameof(FlowLineField.Label), "Left");
                    rb.AddComponentParameter(2, "Value", (object?)model.Left);
                    rb.AddComponentParameter(3, "ValueChanged", EventCallback.Factory.Create<string?>(this, v => model.Left = v));
                    rb.AddComponentParameter(4, "ValueExpression", (Expression<Func<string?>>)(() => model.Left));
                    rb.CloseComponent();
                    rb.OpenComponent<FlowLineField>(5);
                    rb.AddComponentParameter(6, nameof(FlowLineField.Label), "Right");
                    rb.AddComponentParameter(7, "Value", (object?)model.Right);
                    rb.AddComponentParameter(8, "ValueChanged", EventCallback.Factory.Create<string?>(this, v => model.Right = v));
                    rb.AddComponentParameter(9, "ValueExpression", (Expression<Func<string?>>)(() => model.Right));
                    rb.CloseComponent();
                }));
                b.CloseComponent();
            })));

        cut.Find("form").Submit();   // Left is required → invalid

        Assert.Single(cut.FindAll(".lf-invalid"));
        var row = cut.Find(".flow-field-two");
        // Exactly two direct children, both .lf — the message did not become a third flex child.
        Assert.Equal(2, row.Children.Length);
        Assert.All(row.Children, c => Assert.Contains("lf", c.ClassList));
        // The error is inside the first field, not loose in the row.
        var first = row.Children[0];
        Assert.NotNull(first.QuerySelector(".lf-msg"));
        Assert.Empty(row.QuerySelectorAll(":scope > .lf-msg"));
    }
}
