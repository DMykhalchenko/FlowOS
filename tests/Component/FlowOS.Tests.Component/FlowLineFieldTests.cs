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
    public void LabelUp_KeepsTheLabelRaised_AndTheDefaultDoesNot()
    {
        var raised = Render<FlowLineField>(p => p.Add(x => x.Label, "Phone").Add(x => x.LabelUp, true));
        var resting = Render<FlowLineField>(p => p.Add(x => x.Label, "Phone"));

        Assert.NotEmpty(raised.FindAll(".lf.lf-label-up"));
        Assert.Empty(resting.FindAll(".lf-label-up"));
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
        Assert.Equal("Name is required", cut.Find(".lf-msg-text").TextContent);   // the icon sits beside the words, #7649
    }

    [Fact]
    // #7773 — the error sits INSIDE the field box (.lf), not as a sibling after it. As a sibling it became an
    // extra flex child inside FlowFieldRow and rode to the top-right of the row instead of under its field.
    public void InvalidMessage_RendersInsideTheFieldBox_NotAsASibling()
    {
        var model = new Model();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => FieldFragment(model)));
        cut.Find("form").Submit();

        var field = cut.Find(".lf");
        Assert.NotNull(field.QuerySelector(".lf-msg"));                 // the message is a descendant of .lf
        Assert.Equal(cut.FindAll(".lf-msg").Count, field.QuerySelectorAll(".lf-msg").Count);  // every .lf-msg is inside .lf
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

    // #4847 — MaxLength sets the native attribute so the browser refuses further keystrokes; that is
    // the mechanism that makes an over-column-width SaveChanges failure unreachable from the form.
    [Fact]
    public void MaxLength_SetsNativeMaxlengthAttribute()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Meta title")
            .Add(x => x.Value, string.Empty)
            .Add(x => x.MaxLength, 300));

        Assert.Equal("300", cut.Find("input.lf-input").GetAttribute("maxlength"));
    }

    // #4847 — CounterThreshold renders live, per keystroke: unlike the rest of this component it must
    // NOT wait for commit/blur, since a counter that only updates on blur is not a counter at all.
    [Fact]
    public void CounterThreshold_UpdatesLiveOnInput_BeforeCommit()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Meta title")
            .Add(x => x.Value, string.Empty)
            .Add(x => x.CounterThreshold, 60));

        Assert.Equal("0/60", cut.Find(".lf-counter").TextContent);

        cut.Find("input.lf-input").Input(new string('a', 65));

        Assert.Equal("65/60", cut.Find(".lf-counter").TextContent);
        Assert.Contains("lf-counter-over", cut.Find(".lf-counter").ClassList);
    }

    [Fact]
    public void CounterThreshold_Unset_RendersNoCounter()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Name")
            .Add(x => x.Value, string.Empty));

        Assert.Empty(cut.FindAll(".lf-counter"));
    }

    // ── D45 (#7649): the error, the hint, the optional mark and the ✓ ──────────────────────────────────────────────

    [Fact]
    public void InvalidField_TiesItsErrorToTheInput_AndSaysItWithAnIconAndWords()
    {
        var model = new Model();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => FieldFragment(model)));

        cut.Find("form").Submit();

        var input = cut.Find("input.lf-input");
        var message = cut.Find(".lf-msg");
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal(message.Id, input.GetAttribute("aria-describedby"));
        Assert.False(string.IsNullOrEmpty(message.Id));
        Assert.Equal("Name is required", cut.Find(".lf-msg-text").TextContent);
        Assert.Single(message.QuerySelectorAll(".lf-msg-icon svg"));
    }

    [Fact]
    public void ValidField_HasNeitherInvalidNorDescribedby_WithoutAHint()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Name")
            .Add(x => x.Value, "Ok"));

        var input = cut.Find("input.lf-input");
        Assert.Null(input.GetAttribute("aria-invalid"));
        Assert.Null(input.GetAttribute("aria-describedby"));
    }

    [Fact]
    public void Hint_IsTiedToTheInput()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Name")
            .Add(x => x.Value, string.Empty)
            .Add(x => x.Hint, "What this is for"));

        Assert.Equal(cut.Find(".lf-hint").Id, cut.Find("input.lf-input").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void InvalidFieldWithAHint_DescribesItselfByTheErrorFirst_ThenTheHint()
    {
        var model = new Model();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => (RenderFragment)(builder =>
            {
                builder.OpenComponent<DataAnnotationsValidator>(0);
                builder.CloseComponent();
                builder.OpenComponent<FlowLineField>(1);
                builder.AddComponentParameter(2, nameof(FlowLineField.Label), "Name");
                builder.AddComponentParameter(3, "Value", (object?)model.Name);
                builder.AddComponentParameter(4, "ValueChanged", EventCallback.Factory.Create<string?>(this, v => model.Name = v));
                builder.AddComponentParameter(5, "ValueExpression", (Expression<Func<string?>>)(() => model.Name));
                builder.AddComponentParameter(6, nameof(FlowLineField.Hint), "What this is for");
                builder.CloseComponent();
            })));

        cut.Find("form").Submit();

        Assert.Equal($"{cut.Find(".lf-msg").Id} {cut.Find(".lf-hint").Id}", cut.Find("input.lf-input").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void Optional_MarksTheLabel_AndRequiredDoesNot()
    {
        var optional = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Nickname").Add(x => x.Value, string.Empty).Add(x => x.Optional, true));
        var required = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Name").Add(x => x.Value, string.Empty).Add(x => x.Required, true));

        Assert.Contains("optional", optional.Find(".lf-label").TextContent);
        Assert.DoesNotContain("optional", required.Find(".lf-label").TextContent);
        Assert.DoesNotContain("*", required.Find(".lf-label").TextContent);
    }

    [Fact]
    public void ShowValid_DrawsATick_OnlyAfterACommittedValue()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Phone").Add(x => x.Value, string.Empty).Add(x => x.ShowValid, true));
        Assert.Empty(cut.FindAll(".lf-ok"));

        cut.Find("input.lf-input").Change("+380501234567");

        var ok = cut.Find(".lf-ok");
        Assert.Contains("Looks right", ok.TextContent);
    }

    [Fact]
    public void ShowValid_IsOffByDefault()
    {
        var cut = Render<FlowLineField>(p => p
            .Add(x => x.Label, "Name").Add(x => x.Value, string.Empty));

        cut.Find("input.lf-input").Change("hello");

        Assert.Empty(cut.FindAll(".lf-ok"));
    }

    [Fact]
    public void ShowValid_NeverDrawsATick_OnAFieldInError()
    {
        var model = new Model();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => (RenderFragment)(builder =>
            {
                builder.OpenComponent<DataAnnotationsValidator>(0);
                builder.CloseComponent();
                builder.OpenComponent<FlowLineField>(1);
                builder.AddComponentParameter(2, nameof(FlowLineField.Label), "Name");
                builder.AddComponentParameter(3, "Value", (object?)model.Name);
                builder.AddComponentParameter(4, "ValueChanged", EventCallback.Factory.Create<string?>(this, v => model.Name = v));
                builder.AddComponentParameter(5, "ValueExpression", (Expression<Func<string?>>)(() => model.Name));
                builder.AddComponentParameter(6, nameof(FlowLineField.ShowValid), true);
                builder.CloseComponent();
            })));

        cut.Find("form").Submit();

        Assert.Single(cut.FindAll(".lf-invalid"));
        Assert.Empty(cut.FindAll(".lf-ok"));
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
