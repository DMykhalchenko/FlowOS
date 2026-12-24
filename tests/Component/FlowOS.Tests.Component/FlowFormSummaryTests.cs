using System.ComponentModel.DataAnnotations;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Xunit;

namespace FlowOS.Tests.Component;

// D45-V3 (#7649 part 2) — the form-level half of validation: the submit key is always live, a submit with errors puts the focus on the first invalid
// field, and from two errors a summary names the fields, each a link that focuses it. Rendered through bUnit, so the registry, the EditContext events and
// the real FlowLineField registration are the real ones, not assumed. Component tests resolve the EN copy.
public sealed class FlowFormSummaryTests : FlowOSTestContext
{
    private sealed class Model
    {
        [Required(ErrorMessage = "Name is required")]
        public string? Name { get; set; }

        [Required(ErrorMessage = "Phone is required")]
        public string? Phone { get; set; }

        [Required(ErrorMessage = "Email is required")]
        public string? Email { get; set; }
    }

    // The page order the summary asks the browser for (js/form-order.js). A test says what the browser answers; one that does not care gets «cannot say»
    // — the same JSException a dropped connection or a missing script gives — and the summary keeps the order of drawing.
    private bool _browserConfigured;

    private BunitJSModuleInterop BrowserSays(params string[] ids)
    {
        var module = JSInterop.SetupModule($"./js/form-order.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Setup<string[]>("orderByDocument", _ => true).SetResult(ids);
        _browserConfigured = true;
        return module;
    }

    private void BrowserCannotSay()
    {
        JSInterop.SetupModule($"./js/form-order.js?v={FlowOS.Web.AssetVersion.Current}")
            .Setup<string[]>("orderByDocument", _ => true)
            .SetException(new Microsoft.JSInterop.JSException("no script"));
        _browserConfigured = true;
    }

    private IRenderedComponent<EditForm> RenderForm(Model model, bool withSummary = true)
    {
        if (!_browserConfigured)
            BrowserCannotSay();

        return Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, (RenderFragment<EditContext>)(_ => builder =>
            {
                builder.OpenComponent<DataAnnotationsValidator>(0);
                builder.CloseComponent();
                if (withSummary)
                {
                    builder.OpenComponent<FlowFormSummary>(1);
                    builder.CloseComponent();
                }

                builder.AddContent(2, FieldOf("Name", model.Name, v => model.Name = v, () => model.Name));
                builder.AddContent(3, FieldOf("Phone", model.Phone, v => model.Phone = v, () => model.Phone));
                builder.AddContent(4, FieldOf("Email", model.Email, v => model.Email = v, () => model.Email));
            })));
    }

    // A field as a render fragment. Sequence numbers are literals (ASP0006), and the caller places it with its own literal.
    private static RenderFragment FieldOf(string label, string? value, Action<string?> set, System.Linq.Expressions.Expression<Func<string?>> expression) => builder =>
    {
        builder.OpenComponent<FlowLineField>(0);
        builder.AddAttribute(1, nameof(FlowLineField.Label), label);
        builder.AddAttribute(2, nameof(FlowLineField.Value), value);
        builder.AddAttribute(3, nameof(FlowLineField.ValueChanged), EventCallback.Factory.Create<string?>(new object(), set));
        builder.AddAttribute(4, nameof(FlowLineField.ValueExpression), expression);
        builder.CloseComponent();
    };

    // D45-V1 (#8110, D52-X97): a field that already shows an error is re-checked while it is typed in, 300 ms after the last keystroke; a field with none waits for its commit.
    [Fact]
    public void AFieldThatShowsAnError_IsRecheckedWhileTyping_AndTheMessageGoes()
    {
        var model = new Model();
        var cut = RenderForm(model);
        cut.Find("form").Submit();
        Assert.Contains("Name is required", cut.Markup);

        cut.FindAll("input")[0].Input("Ann");

        cut.WaitForAssertion(() => Assert.DoesNotContain("Name is required", cut.Markup), TimeSpan.FromSeconds(3));
        Assert.Equal("Ann", model.Name);
        Assert.Contains("Phone is required", cut.Markup);
    }

    [Fact]
    public async Task AFieldWithNoError_IsNotCommittedWhileTyping()
    {
        var model = new Model();
        var cut = RenderForm(model);

        cut.FindAll("input")[0].Input("Ann");
        await Task.Delay(LiveDelay);

        Assert.Null(model.Name);
    }

    private static readonly TimeSpan LiveDelay = TimeSpan.FromMilliseconds(700);

    [Fact]
    public void BeforeTheFirstSubmit_ThereIsNoSummary_AndNoFocusMove()
    {
        var cut = RenderForm(new Model());

        Assert.Empty(cut.FindAll("[data-testid=form-summary]"));
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Identifier.Contains("focus", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ASubmitWithTwoOrMoreErrors_ShowsTheSummary_InTheOrderTheFieldsWereDrawn()
    {
        var cut = RenderForm(new Model());

        cut.Find("form").Submit();

        var summary = cut.Find("[data-testid=form-summary]");
        Assert.Equal("alert", summary.GetAttribute("role"));
        Assert.Contains("Check 3 fields:", summary.TextContent);
        Assert.Equal(["Name", "Phone", "Email"], summary.QuerySelectorAll("a.ffs-link").Select(a => a.TextContent));
    }

    // A link is a real anchor to the field's own input, so it works before any script does.
    [Fact]
    public void EachLink_IsAnAnchorToItsFieldsInput()
    {
        var cut = RenderForm(new Model());
        cut.Find("form").Submit();

        var hrefs = cut.FindAll("a.ffs-link").Select(a => a.GetAttribute("href")!).ToList();
        var ids = cut.FindAll("input.lf-input").Select(i => "#" + i.Id).ToList();

        Assert.Equal(ids, hrefs);
    }

    [Fact]
    public void FixingAField_RemovesItFromTheSummary_AndAtFewerThanTwoTheSummaryGoes()
    {
        var model = new Model();
        var cut = RenderForm(model);
        cut.Find("form").Submit();
        Assert.Equal(3, cut.FindAll("a.ffs-link").Count);

        cut.FindAll("input.lf-input")[0].Change("Олена");
        cut.WaitForAssertion(() => Assert.Equal(["Phone", "Email"], cut.FindAll("a.ffs-link").Select(a => a.TextContent)));

        cut.FindAll("input.lf-input")[1].Change("+380671112233");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=form-summary]")));
    }

    // The logic of the focus, on registrations whose focus is observable: which field takes it, and when. The real FlowLineField's registration is
    // checked separately below. A validator that fails the fields named in `failing` stands in for the form's own rules.
    private sealed class Probe
    {
        public Probe(params string[] failing)
        {
            Model = new object();
            Context = new EditContext(Model);
            _store = new ValidationMessageStore(Context);
            Context.OnValidationRequested += (_, _) =>
            {
                _store.Clear();
                foreach (var name in failing)
                    _store.Add(_fields[name], $"{name} is wrong");

                // What every real validator does after it has spoken (DataAnnotationsValidator does the same): tell the form the state changed.
                Context.NotifyValidationStateChanged();
            };
        }

        public object Model { get; }
        public EditContext Context { get; }
        public List<string> Focused { get; } = [];
        public IReadOnlyList<string> Order => [.. _fields.Keys];

        private readonly ValidationMessageStore _store;
        private readonly Dictionary<string, FieldIdentifier> _fields = [];

        public IDisposable Add(string name)
        {
            // A distinct FieldIdentifier per name: the model object is shared, the field name is the name.
            var identifier = new FieldIdentifier(Model, name);
            _fields[name] = identifier;
            return FormFieldRegistry.For(Context).Register(identifier, $"id-{name}", () => name, () =>
            {
                Focused.Add(name);
                return ValueTask.CompletedTask;
            });
        }
    }

    private IRenderedComponent<CascadingValue<EditContext>> RenderSummary(Probe probe)
    {
        if (!_browserConfigured)
            BrowserCannotSay();

        return Render<CascadingValue<EditContext>>(p => p
            .Add(x => x.Value, probe.Context)
            .Add(x => x.IsFixed, true)
            .AddChildContent<FlowFormSummary>());
    }

    [Fact]
    public void ASubmitWithOneError_FocusesThatField_AndShowsNoSummary()
    {
        var probe = new Probe("Email");
        using var a = probe.Add("Name");
        using var b = probe.Add("Phone");
        using var c = probe.Add("Email");
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.ValidateAsync());

        Assert.Empty(cut.FindAll("[data-testid=form-summary]"));
        cut.WaitForAssertion(() => Assert.Equal(["Email"], probe.Focused));
    }

    [Fact]
    public void ASubmitWithErrors_FocusesTheFirstInvalidField_NotTheLastOne()
    {
        var probe = new Probe("Phone", "Email");
        using var a = probe.Add("Name");
        using var b = probe.Add("Phone");
        using var c = probe.Add("Email");
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.ValidateAsync());

        cut.WaitForAssertion(() => Assert.Equal(["Phone"], probe.Focused));
        Assert.Equal(2, cut.FindAll("a.ffs-link").Count);
    }

    [Fact]
    public void ASubmitWithNoErrors_MovesNoFocus_AndShowsNoSummary()
    {
        var probe = new Probe();
        using var a = probe.Add("Name");
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.ValidateAsync());

        Assert.Empty(cut.FindAll("[data-testid=form-summary]"));
        Assert.Empty(probe.Focused);
    }

    [Fact]
    public void PressingALink_FocusesThatField_AndTheSubmitFocusIsNotRepeated()
    {
        var probe = new Probe("Name", "Phone", "Email");
        using var a = probe.Add("Name");
        using var b = probe.Add("Phone");
        using var c = probe.Add("Email");
        var cut = RenderSummary(probe);
        cut.InvokeAsync(() => probe.Context.ValidateAsync());
        cut.WaitForAssertion(() => Assert.Equal(["Name"], probe.Focused));

        cut.FindAll("a.ffs-link")[2].Click();

        Assert.Equal(["Name", "Email"], probe.Focused);
    }

    // The real field joins the registry of its form when drawn, with its own label and the id of its input, and leaves when it is gone.
    [Fact]
    public void ARealFlowLineField_JoinsTheFormsRegistry_WithItsLabelAndItsInputId_AndLeavesWhenDisposed()
    {
        EditContext? captured = null;
        var model = new Model();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, (RenderFragment<EditContext>)(ctx => builder =>
            {
                captured = ctx;
                builder.AddContent(2, FieldOf("Name", model.Name, v => model.Name = v, () => model.Name));
                builder.AddContent(3, FieldOf("Phone", model.Phone, v => model.Phone = v, () => model.Phone));
            })));

        var fields = FormFieldRegistry.For(captured!).Fields;

        Assert.Equal(["Name", "Phone"], fields.Select(f => f.Label()));
        Assert.Equal(cut.FindAll("input.lf-input").Select(i => i.Id), fields.Select(f => f.ElementId));

        cut.Render(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, (RenderFragment<EditContext>)(_ => builder =>
                builder.AddContent(2, FieldOf("Name", model.Name, v => model.Name = v, () => model.Name)))));
        Assert.Equal(["Name"], FormFieldRegistry.For(captured!).Fields.Select(f => f.Label()));
    }

    private sealed class NotesModel
    {
        [Required(ErrorMessage = "Name is required")]
        public string? Name { get; set; }

        [Required(ErrorMessage = "Notes are required")]
        public string? Notes { get; set; }
    }

    // FlowTextarea is a field too (#7649 part 4): it registers, so the summary names it and links to its own textarea, beside a FlowLineField.
    [Fact]
    public void AFlowTextarea_JoinsTheSummary_BesideAFlowLineField_WithALinkToItsTextarea()
    {
        BrowserCannotSay();
        var model = new NotesModel();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, (RenderFragment<EditContext>)(_ => builder =>
            {
                builder.OpenComponent<DataAnnotationsValidator>(0);
                builder.CloseComponent();
                builder.OpenComponent<FlowFormSummary>(1);
                builder.CloseComponent();
                builder.AddContent(2, FieldOf("Name", model.Name, v => model.Name = v, () => model.Name));
                builder.OpenComponent<FlowTextarea>(3);
                builder.AddAttribute(4, nameof(FlowTextarea.Label), "Notes");
                builder.AddAttribute(5, nameof(FlowTextarea.Value), model.Notes);
                builder.AddAttribute(6, nameof(FlowTextarea.ValueChanged), EventCallback.Factory.Create<string?>(new object(), (string? v) => model.Notes = v));
                builder.AddAttribute(7, nameof(FlowTextarea.ValueExpression), (System.Linq.Expressions.Expression<Func<string?>>)(() => model.Notes));
                builder.CloseComponent();
            })));

        cut.Find("form").Submit();

        var links = cut.FindAll("a.ffs-link");
        Assert.Equal(["Name", "Notes"], links.Select(a => a.TextContent));
        Assert.Equal("#" + cut.Find("textarea").Id, links[1].GetAttribute("href"));
    }

    private sealed class WhenModel
    {
        [Required(ErrorMessage = "Name is required")]
        public string? Name { get; set; }

        [Required(ErrorMessage = "Date is required")]
        public string? Start { get; set; }
    }

    private static RenderFragment DateTimeOf(WhenModel model, string label, bool timeOnly) => builder =>
    {
        builder.OpenComponent<FlowDateTimeField>(0);
        builder.AddAttribute(1, nameof(FlowDateTimeField.Label), label);
        builder.AddAttribute(2, nameof(FlowDateTimeField.DateOnlyMode), !timeOnly);
        builder.AddAttribute(3, nameof(FlowDateTimeField.TimeOnlyMode), timeOnly);
        builder.AddAttribute(4, nameof(FlowDateTimeField.Value), model.Start);
        builder.AddAttribute(5, nameof(FlowDateTimeField.ValueChanged), EventCallback.Factory.Create<string?>(new object(), (string? v) => model.Start = v));
        builder.AddAttribute(6, nameof(FlowDateTimeField.ValueExpression), (System.Linq.Expressions.Expression<Func<string?>>)(() => model.Start));
        builder.CloseComponent();
    };

    // FlowDateTimeField registers too (#7649 part 6): its trigger carries the id the summary links to. The date and the time of ONE value are two
    // controls and one error — the time instance does not register, and two date instances on the same value are named once.
    [Fact]
    public void AFlowDateTimeField_JoinsTheSummary_ItsTriggerIsTheLinkTarget_AndOneValueIsNamedOnce()
    {
        BrowserCannotSay();
        var model = new WhenModel();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, (RenderFragment<EditContext>)(_ => builder =>
            {
                builder.OpenComponent<DataAnnotationsValidator>(0);
                builder.CloseComponent();
                builder.OpenComponent<FlowFormSummary>(1);
                builder.CloseComponent();
                builder.AddContent(2, FieldOf("Name", model.Name, v => model.Name = v, () => model.Name));
                builder.AddContent(3, DateTimeOf(model, "Date", timeOnly: false));
                builder.AddContent(4, DateTimeOf(model, "Time", timeOnly: true));
                builder.AddContent(5, DateTimeOf(model, "Date again", timeOnly: false));
            })));

        cut.Find("form").Submit();

        var links = cut.FindAll("a.ffs-link");
        Assert.Equal(["Name", "Date"], links.Select(a => a.TextContent));
        Assert.Equal("#" + cut.Find("button.dtf-trigger").Id, links[1].GetAttribute("href"));
        Assert.Contains("Check 2 fields:", cut.Find("[data-testid=form-summary]").TextContent);
    }

    // The registry keeps the order of DRAWING; the page order is the browser's to say (QA #8084: a block drawn again between two fields registers after
    // the second one). Here the browser's answer is controlled: B was drawn after C but stands before it, and the summary and the focus follow the browser.
    [Fact]
    public void WhenTheBrowserSaysAFieldDrawnLaterStandsEarlier_TheSummaryAndTheFocusFollowThePage()
    {
        BrowserSays("id-B", "id-C");
        var probe = new Probe("B", "C");
        using var a = probe.Add("A");
        using var c = probe.Add("C");
        using var b = probe.Add("B");   // drawn after C, standing before it
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.ValidateAsync());

        cut.WaitForAssertion(() => Assert.Equal(["B", "C"], cut.FindAll("a.ffs-link").Select(l => l.TextContent)));
        cut.WaitForAssertion(() => Assert.Equal(["B"], probe.Focused));
    }

    // No answer from the browser (no script, a dropped connection): the order of drawing stands, and nothing throws.
    [Fact]
    public void WhenTheBrowserCannotSay_TheOrderOfDrawingStands()
    {
        var probe = new Probe("B", "C");
        using var a = probe.Add("A");
        using var c = probe.Add("C");
        using var b = probe.Add("B");
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.ValidateAsync());

        cut.WaitForAssertion(() => Assert.Equal(["C", "B"], cut.FindAll("a.ffs-link").Select(l => l.TextContent)));
        cut.WaitForAssertion(() => Assert.Equal(["C"], probe.Focused));
    }

    // A fresh submit asks again: the fields may have moved since the last one.
    [Fact]
    public void AFreshSubmit_AsksTheBrowserForThePageOrderAgain()
    {
        var module = BrowserSays("id-C", "id-B");
        var probe = new Probe("B", "C");
        using var a = probe.Add("C");
        using var b = probe.Add("B");
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.ValidateAsync());
        cut.WaitForAssertion(() => Assert.Single(module.Invocations["orderByDocument"]));
        cut.InvokeAsync(() => probe.Context.ValidateAsync());

        cut.WaitForAssertion(() => Assert.Equal(2, module.Invocations["orderByDocument"].Count));
    }

    [Fact]
    public void AFormWithoutTheSummary_ShowsNone_AndStillMarksItsFields()
    {
        var cut = RenderForm(new Model(), withSummary: false);

        cut.Find("form").Submit();

        Assert.Empty(cut.FindAll("[data-testid=form-summary]"));
        Assert.Equal(3, cut.FindAll(".lf-invalid").Count);
    }
}
