using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Xunit;

namespace FlowOS.Tests.Component;

// #2202 — FlowTextarea is the multiline sibling of FlowLineField: renders a <textarea>, keeps the
// standalone Value/OnValueChange contract outside an EditForm, and gains inline field validation
// (.lfa-invalid + .lfa-msg) inside one.
public sealed class FlowTextareaTests : FlowOSTestContext
{
    private sealed class Model
    {
        [Required(ErrorMessage = "Body is required")]
        public string? Body { get; set; }
    }

    [Fact]
    public void Standalone_RendersTextarea_FiresOnValueChange_NoValidationState()
    {
        string? captured = null;
        var cut = Render<FlowTextarea>(p => p
            .Add(x => x.Label, "Body")
            .Add(x => x.Value, string.Empty)
            .Add(x => x.OnValueChange, EventCallback.Factory.Create<ChangeEventArgs>(this, e => captured = e.Value?.ToString())));

        cut.Find("textarea.lfa-input").Change("hello world");

        Assert.Equal("hello world", captured);
        Assert.Empty(cut.FindAll(".lfa-invalid"));
        Assert.Empty(cut.FindAll(".lfa-msg"));
    }

    [Fact]
    public void InsideEditForm_InvalidRequiredField_ShowsInlineValidationOnSubmit()
    {
        var model = new Model();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => Fragment(model)));

        Assert.Empty(cut.FindAll(".lfa-invalid"));

        cut.Find("form").Submit();

        Assert.Single(cut.FindAll(".lfa-invalid"));
        Assert.Equal("Body is required", cut.Find(".lfa-msg").TextContent);
    }

    private RenderFragment Fragment(Model model) => builder =>
    {
        builder.OpenComponent<DataAnnotationsValidator>(0);
        builder.CloseComponent();

        builder.OpenComponent<FlowTextarea>(1);
        builder.AddComponentParameter(2, nameof(FlowTextarea.Label), "Body");
        builder.AddComponentParameter(3, "Value", (object?)model.Body);
        builder.AddComponentParameter(4, "ValueChanged",
            EventCallback.Factory.Create<string?>(this, v => model.Body = v));
        builder.AddComponentParameter(5, "ValueExpression", (Expression<Func<string?>>)(() => model.Body));
        builder.CloseComponent();
    };
}
