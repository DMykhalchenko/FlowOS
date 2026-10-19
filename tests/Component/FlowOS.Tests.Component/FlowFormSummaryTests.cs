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

    private IRenderedComponent<EditForm> RenderForm(Model model, bool withSummary = true) =>
        Render<EditForm>(p => p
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

                Field(builder, 2, "Name", model.Name, v => model.Name = v, () => model.Name);
                Field(builder, 3, "Phone", model.Phone, v => model.Phone = v, () => model.Phone);
                Field(builder, 4, "Email", model.Email, v => model.Email = v, () => model.Email);
            })));

    private static void Field(RenderTreeBuilder builder, int sequence, string label, string? value, Action<string?> set, System.Linq.Expressions.Expression<Func<string?>> expression)
    {
        builder.OpenComponent<FlowLineField>(sequence);
        builder.AddAttribute(sequence + 100, nameof(FlowLineField.Label), label);
        builder.AddAttribute(sequence + 200, nameof(FlowLineField.Value), value);
        builder.AddAttribute(sequence + 300, nameof(FlowLineField.ValueChanged), EventCallback.Factory.Create<string?>(new object(), set));
        builder.AddAttribute(sequence + 400, nameof(FlowLineField.ValueExpression), expression);
        builder.CloseComponent();
    }

    [Fact]
    public void BeforeTheFirstSubmit_ThereIsNoSummary_AndNoFocusMove()
    {
        var cut = RenderForm(new Model());

        Assert.Empty(cut.FindAll("[data-testid=form-summary]"));
        Assert.Empty(JSInterop.Invocations.Where(i => i.Identifier.Contains("focus", StringComparison.OrdinalIgnoreCase)));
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

        var hrefs = cut.FindAll("a.ffs-link").Select(a => a.GetAttribute("href")).ToList();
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

    private IRenderedComponent<CascadingValue<EditContext>> RenderSummary(Probe probe) =>
        Render<CascadingValue<EditContext>>(p => p
            .Add(x => x.Value, probe.Context)
            .Add(x => x.IsFixed, true)
            .AddChildContent<FlowFormSummary>());

    [Fact]
    public void ASubmitWithOneError_FocusesThatField_AndShowsNoSummary()
    {
        var probe = new Probe("Email");
        using var a = probe.Add("Name");
        using var b = probe.Add("Phone");
        using var c = probe.Add("Email");
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.Validate());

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

        cut.InvokeAsync(() => probe.Context.Validate());

        cut.WaitForAssertion(() => Assert.Equal(["Phone"], probe.Focused));
        Assert.Equal(2, cut.FindAll("a.ffs-link").Count);
    }

    [Fact]
    public void ASubmitWithNoErrors_MovesNoFocus_AndShowsNoSummary()
    {
        var probe = new Probe();
        using var a = probe.Add("Name");
        var cut = RenderSummary(probe);

        cut.InvokeAsync(() => probe.Context.Validate());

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
        cut.InvokeAsync(() => probe.Context.Validate());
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
                Field(builder, 2, "Name", model.Name, v => model.Name = v, () => model.Name);
                Field(builder, 3, "Phone", model.Phone, v => model.Phone = v, () => model.Phone);
            })));

        var fields = FormFieldRegistry.For(captured!).Fields;

        Assert.Equal(["Name", "Phone"], fields.Select(f => f.Label()));
        Assert.Equal(cut.FindAll("input.lf-input").Select(i => i.Id), fields.Select(f => f.ElementId));

        cut.Render(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, (RenderFragment<EditContext>)(_ => builder =>
                Field(builder, 2, "Name", model.Name, v => model.Name = v, () => model.Name))));
        Assert.Equal(["Name"], FormFieldRegistry.For(captured!).Fields.Select(f => f.Label()));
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
