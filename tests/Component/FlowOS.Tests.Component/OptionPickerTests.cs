using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

public sealed class OptionPickerTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<PickerOption<Guid?>> ThreeOptions =
    [
        new(Guid.NewGuid(), "Перший візит"),
        new(Guid.NewGuid(), "Про простір"),
        new(Guid.NewGuid(), "Ціни"),
    ];

    private static readonly IReadOnlyList<PickerOption<Guid?>> SixOptions =
        [.. Enumerable.Range(1, 6).Select(i => new PickerOption<Guid?>(Guid.NewGuid(), $"Зала {i}"))];

    // #6135 — the Clearable "Немає" chip is semantically selected whenever Value is null (exactly the
    // state a freshly-added LearningPath step starts in), but its markup never carried opt-chip--sel or
    // the check glyph: only the Options loop computed isSel. Every chip therefore rendered identical and
    // unselected-looking, which a live tester read as "absolutely uninformative."
    [Fact]
    public void OptionPicker_ClearableChip_ShowsSelected_WhenValueIsNull()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Clearable, true)
            .Add(x => x.Value, (Guid?)null));

        var clearChip = cut.Find(".opt-inline .opt-chip");

        Assert.Contains("opt-chip--sel", clearChip.ClassList);
        Assert.Equal("true", clearChip.GetAttribute("aria-checked"));
        Assert.NotNull(clearChip.QuerySelector("svg"));
    }

    [Fact]
    public void OptionPicker_ClearableChip_NotSelected_WhenAnOptionIsPicked()
    {
        var selected = ThreeOptions[0];

        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Clearable, true)
            .Add(x => x.Value, selected.Value));

        var clearChip = cut.Find(".opt-inline .opt-chip");

        Assert.DoesNotContain("opt-chip--sel", clearChip.ClassList);
        Assert.Equal("false", clearChip.GetAttribute("aria-checked"));
        Assert.Null(clearChip.QuerySelector("svg"));
    }

    // #6723 — the Inline container rendered `op-inline` while every rule in app.css was written for
    // `.opt-inline`, so it computed display:block with no gap and chips sat 0px apart at every call
    // site. Both sides were self-consistent, which is why nothing failed: this ties the class the
    // component renders to a rule that actually exists.
    [Fact]
    public void OptionPicker_InlineContainerClass_HasARuleInAppCss()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Value, (Guid?)null));

        var containerClass = cut.Find("[role=radiogroup]").ClassList.Single();

        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var css = File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));

        Assert.Contains($"\n.{containerClass} {{", css);
    }

    // #6727 — the add action used to be a dashed chip INSIDE the radiogroup, so it read as one more
    // value to pick. It is an action: outside the group, never a chip, never role=radio.
    [Fact]
    public void OptionPicker_AddNew_IsOutsideTheRadiogroup_AndNotAChip()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Value, (Guid?)null)
            .Add(x => x.Required, true)
            .Add(x => x.AddNewLabel, "Додати викладача")
            .Add(x => x.OnAddNew, () => { }));

        var group = cut.Find("[role=radiogroup]");
        Assert.Equal(ThreeOptions.Count, group.QuerySelectorAll("[role=radio]").Length);
        Assert.DoesNotContain("Додати викладача", group.TextContent);

        var add = cut.Find(".op-add");
        Assert.Contains("Додати викладача", add.TextContent);
        Assert.DoesNotContain("opt-chip", add.ClassList);
        Assert.Null(add.GetAttribute("role"));
    }

    // #6727 (owner ruling 2026-10-01) — 2–3 radios speak the Segment language: the container carries
    // opt-seg and the moving line, the selected option no check glyph (the line is the non-colour cue).
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void OptionPicker_TwoOrThreeRadios_RenderAsSegment(int count)
    {
        var options = ThreeOptions.Take(count).ToList();

        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, options)
            .Add(x => x.Required, true)
            .Add(x => x.Value, options[1].Value));

        var group = cut.Find("[role=radiogroup]");
        Assert.Contains("opt-seg", group.ClassList);
        Assert.Single(group.QuerySelectorAll(".opt-seg-line"));

        var radios = group.QuerySelectorAll("[role=radio]");
        Assert.Equal(count, radios.Length);
        Assert.Equal("true", radios[1].GetAttribute("aria-checked"));
        Assert.Contains("opt-chip--sel", radios[1].ClassList);
        Assert.Null(group.QuerySelector("svg"));
    }

    // The Clearable radio is one of the radios on screen: three options plus it are four, so chips.
    [Fact]
    public void OptionPicker_FourRadios_StayChips()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Clearable, true)
            .Add(x => x.Value, ThreeOptions[0].Value));

        var group = cut.Find("[role=radiogroup]");
        Assert.DoesNotContain("opt-seg", group.ClassList);
        Assert.Empty(group.QuerySelectorAll(".opt-seg-line"));
        Assert.NotNull(group.QuerySelector(".opt-chip--sel svg"));
    }

    [Fact]
    public void OptionPicker_Segment_ArrowKeyMovesAndCommitsTheSelection()
    {
        Guid? picked = null;

        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Required, true)
            .Add(x => x.Value, ThreeOptions[0].Value)
            .Add(x => x.ValueChanged, (Guid? v) => picked = v));

        cut.Find("[role=radiogroup].opt-seg").KeyDown("ArrowRight");

        Assert.Equal(ThreeOptions[1].Value, picked);
    }

    // #9173 — prod: «Importing a module script failed» from the inline overflow import escaped OnAfterRenderAsync and
    // killed the circuit. The overflow fade is decoration; the picker must render and keep working without it.
    [Fact]
    public void OptionPicker_Inline_KeepsWorking_WhenItsOverflowScriptFailsToLoad()
    {
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new BrowserThatCannotLoadScripts());
        Guid? picked = null;

        var cut = Render<OptionPicker<Guid?>>(p => p
            .Add(x => x.Options, ThreeOptions)
            .Add(x => x.Value, (Guid?)null)
            .Add(x => x.ValueChanged, v => picked = v));
        cut.FindAll(".opt-inline .opt-chip").Single(c => c.TextContent.Contains(ThreeOptions[1].Label)).Click();

        Assert.Equal(ThreeOptions[1].Value, picked);
    }

    // #11756 — only the module can reveal «Показати всі», so without it the two-row clamp hid options for good.
    [Fact]
    public void OptionPicker_Inline_ShowsEveryOption_WhenItsOverflowScriptFailsToLoad()
    {
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(new BrowserThatCannotLoadScripts());

        var cut = Render<OptionPicker<Guid?>>(p => p.Add(x => x.Options, SixOptions));

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(".opt-inline").GetAttribute("data-expanded")));
    }

    [Fact]
    public void OptionPicker_Inline_ShowsEveryOption_WhenTheOverflowMeasurementThrows()
    {
        var module = JSInterop.SetupModule($"./js/opt-overflow.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("observe", _ => true).SetException(new Microsoft.JSInterop.JSException("observe is not a function"));
        module.SetupVoid("unobserve", _ => true).SetVoidResult();

        var cut = Render<OptionPicker<Guid?>>(p => p.Add(x => x.Options, SixOptions));

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find(".opt-inline").GetAttribute("data-expanded")));
    }

    [Fact]
    public void OptionPicker_Inline_KeepsTheClamp_WhenItsOverflowScriptAnswers()
    {
        var cut = Render<OptionPicker<Guid?>>(p => p.Add(x => x.Options, SixOptions));

        Assert.Equal("false", cut.Find(".opt-inline").GetAttribute("data-expanded"));
    }

    // A second render arrives while the first still awaits the import: «not loaded yet» is not «failed to load».
    [Fact]
    public async Task OptionPicker_Inline_KeepsTheClamp_WhenItRendersAgainWhileItsOverflowScriptIsLoading()
    {
        var browser = new BrowserStillLoadingScripts();
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(browser);
        var cut = Render<OptionPicker<Guid?>>(p => p.Add(x => x.Options, SixOptions));

        cut.Render(p => p.Add(x => x.Value, SixOptions[0].Value));
        await cut.InvokeAsync(() => { });

        Assert.Equal("false", cut.Find(".opt-inline").GetAttribute("data-expanded"));
        Assert.Equal(1, browser.Imports);
        // The context is disposed asynchronously and the component waits for its import, so the import has to end (#11846).
        browser.GiveUp();
    }

    // The same tie as OptionPicker_InlineContainerClass_HasARuleInAppCss, for the class that switches
    // the language: a renamed class would silently fall back to chips with a stray line element.
    [Fact]
    public void OptionPicker_SegmentClass_HasARuleInAppCss()
    {
        var css = AppCss();

        Assert.Contains("\n.opt-inline.opt-seg {", css);
        Assert.Contains("\n.opt-seg-line {", css);
    }

    // #11756 — the clamp belongs to the container that can lift it. The duration rows borrow `.opt-inline` and draw no
    // «Показати всі», so a clamp on the bare class hid their third row for good.
    [Fact]
    public void OptionPicker_TwoRowClamp_IsOnlyOnTheContainerThatCanLiftIt()
    {
        var css = AppCss();

        var clamped = System.Text.RegularExpressions.Regex
            .Matches(css, @"^(?<selector>[^\n{}]+)\{[^{}]*max-height:\s*calc\(2 \* 44px \+ 8px\)", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups["selector"].Value.Trim());

        Assert.Equal([".opt-inline[data-expanded=\"false\"]"], clamped);
    }

    private static string AppCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return File.ReadAllText(Path.Combine(dir!, "src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "app.css"));
    }

    // #11774 — the picker is disposed while its overflow script is still loading: the reference that arrives later is released with it, not held until the circuit ends.
    [Fact]
    public async Task OptionPicker_Inline_ReleasesTheOverflowModule_WhenItIsDisposedWhileTheScriptIsStillLoading()
    {
        var browser = new BrowserWhoseScriptArrivesLater();
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(browser);
        var cut = Render<OptionPicker<Guid?>>(p => p.Add(x => x.Options, SixOptions));
        Assert.Equal(1, browser.Imports);
        var module = NSubstitute.Substitute.For<Microsoft.JSInterop.IJSObjectReference>();

        var disposing = cut.Instance.DisposeAsync().AsTask();
        browser.Import.SetResult(module);
        await disposing;

        await NSubstitute.SubstituteExtensions.Received(module, 1).DisposeAsync();
    }

    // #11774 (QA, review of the PR) — the popover's module leaked the same way: a Sheet-mode picker disposed while option-popover.js is still loading releases the module that arrives.
    [Fact]
    public async Task OptionPicker_Sheet_ReleasesThePopoverModule_WhenItIsDisposedWhileTheScriptIsStillLoading()
    {
        var browser = new BrowserWhoseScriptArrivesLater();
        Services.AddSingleton<Microsoft.JSInterop.IJSRuntime>(browser);
        var cut = Render<OptionPicker<Guid?>>(p => p.Add(x => x.Options, ThreeOptions).Add(x => x.Mode, PickerMode.Sheet));
        Assert.True(browser.Imports >= 1);
        var module = NSubstitute.Substitute.For<Microsoft.JSInterop.IJSObjectReference>();

        var disposing = cut.Instance.DisposeAsync().AsTask();
        browser.Import.SetResult(module);
        await disposing;

        await NSubstitute.SubstituteExtensions.Received(module, 1).DisposeAsync();
    }

    private sealed class BrowserWhoseScriptArrivesLater : Microsoft.JSInterop.IJSRuntime
    {
        public TaskCompletionSource<Microsoft.JSInterop.IJSObjectReference> Import { get; } = new();

        public int Imports { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Imports++;
            return new ValueTask<TValue>(Import.Task.ContinueWith(t => (TValue)t.Result, TaskScheduler.Default));
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    private sealed class BrowserStillLoadingScripts : Microsoft.JSInterop.IJSRuntime
    {
        private readonly List<Action> _pending = [];

        public int Imports { get; private set; }

        public void GiveUp() => _pending.ForEach(fail => fail());

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Imports++;
            var load = new TaskCompletionSource<TValue>();
            _pending.Add(() => load.TrySetException(new Microsoft.JSInterop.JSException("Importing a module script failed.")));
            return new ValueTask<TValue>(load.Task);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    private sealed class BrowserThatCannotLoadScripts : Microsoft.JSInterop.IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new Microsoft.JSInterop.JSException("Importing a module script failed.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new Microsoft.JSInterop.JSException("Importing a module script failed.");
    }
}
