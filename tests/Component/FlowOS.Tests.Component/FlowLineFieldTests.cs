using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Xunit;

namespace FlowOS.Tests.Component;

// #2192 — FlowLineField now extends InputBase<string?>: it keeps the standalone Value/OnValueChange
// contract OUTSIDE an EditForm, and gains inline field validation (.lf-invalid + .lf-msg) INSIDE one.
public sealed class FlowLineFieldTests : FlowOSTestContext
{
    private sealed class Model
    {
        [Required(ErrorMessage = "Name is required")]
        public string? Name { get; set; }
    }

    [Fact]
    public void Standalone_FiresOnValueChange_AndShowsNoValidationState()
    {
        string? captured = null;
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Name")
            .Add(x => x.Value, string.Empty)
            .Add(x => x.OnValueChange, EventCallback.Factory.Create<ChangeEventArgs>(this, e => captured = e.Value?.ToString())));

        cut.Find("input.lf-input").Change("hello");

        Assert.Equal("hello", captured);
        Assert.Empty(cut.FindAll(".lf-invalid"));
        Assert.Empty(cut.FindAll(".lf-msg"));
    }

    [Fact]
    public void InsideEditForm_InvalidRequiredField_ShowsInlineValidationOnSubmit()
    {
        var model = new Model();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => FieldFragment(model)));

        Assert.Empty(cut.FindAll(".lf-invalid"));   // no validation until it runs

        cut.Find("form").Submit();                  // Required(Name) fails

        Assert.Single(cut.FindAll(".lf-invalid"));
        Assert.Equal("Name is required", cut.Find(".lf-msg").TextContent);
    }

    [Fact]
    public void InsideEditForm_ValidField_HasNoValidationState()
    {
        var model = new Model { Name = "Ok" };
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => FieldFragment(model)));

        cut.Find("form").Submit();

        Assert.Empty(cut.FindAll(".lf-invalid"));
        Assert.Empty(cut.FindAll(".lf-msg"));
    }

    // #4844 — Hint renders as a caption below the field; the native placeholder stays " " throughout
    // (the floating-label trick), so this is the only way real help text reaches the DOM.
    [Fact]
    public void Hint_RendersAsCaption_AndInputPlaceholderStaysASingleSpace()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Meta-заголовок")
            .Add(x => x.Value, string.Empty)
            .Add(x => x.Hint, "Замінити заголовок сторінки для пошукових систем"));

        Assert.Equal("Замінити заголовок сторінки для пошукових систем", cut.Find(".lf-hint").TextContent);
        Assert.Equal(" ", cut.Find("input.lf-input").GetAttribute("placeholder"));
    }

    [Fact]
    public void Hint_Unset_RendersNoCaption()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Name")
            .Add(x => x.Value, string.Empty));

        Assert.Empty(cut.FindAll(".lf-hint"));
    }

    private RenderFragment FieldFragment(Model model) => builder =>
    {
        builder.OpenComponent<DataAnnotationsValidator>(0);
        builder.CloseComponent();

        builder.OpenComponent<FlowLineField>(1);
        builder.AddComponentParameter(2, nameof(FlowLineField.Label), "Name");
        builder.AddComponentParameter(3, "Value", (object?)model.Name);
        builder.AddComponentParameter(4, "ValueChanged",
            EventCallback.Factory.Create<string?>(this, v => model.Name = v));
        builder.AddComponentParameter(5, "ValueExpression", (Expression<Func<string?>>)(() => model.Name));
        builder.CloseComponent();
    };
}
