// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 (D13-W2…W4) — the shell of the wizard: the dock of every state, the progress, and what the shell does NOT do (it never moves the step).
// The dock set is asserted from the real ShellDockState, the way FlowCreatePanelTests asserts the sibling panel.
public sealed class FlowWizardShellTests : FlowOSTestContext
{
    private static readonly string[] Titles = ["Що за заняття", "Коли", "Де", "Хто й скільки", "Перевірка"];
    private static readonly RenderFragment Body = b => b.AddMarkupContent(0, "<p class=\"step-body\">body</p>");

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private IRenderedComponent<FlowWizardShell> RenderShell(
        WizardMode mode = WizardMode.Create, int step = 1, bool canNext = true, string? title = null, string? finish = null,
        EventCallback<int> onStepRequested = default, EventCallback onNext = default, string? nextLabel = null)
        => Render<FlowWizardShell>(p => p
            .Add(c => c.Mode, mode)
            .Add(c => c.Step, step)
            .Add(c => c.StepTitles, Titles)
            .Add(c => c.Eyebrow, mode == WizardMode.Create ? "Нове заняття" : "Зміна заняття")
            .Add(c => c.Title, title)
            .Add(c => c.CanNext, canNext)
            .Add(c => c.FinishLabel, finish)
            .Add(c => c.NextLabel, nextLabel)
            .Add(c => c.OnStepRequested, onStepRequested)
            .Add(c => c.OnNext, onNext.HasDelegate ? onNext : EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnBack, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnDraft, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnFinish, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnSave, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.ChildContent, Body));

    private string[] KeyLabels() => Dock.Current!.Keys!.Select(k => k.Label).ToArray();

    // #9483 (boards DeskWizard…): the steps stand in a list of their own — done with a ✓, the current marked, the rest numbered — the same buttons the bars at the top are; the CSS shows one or the other by width.
    [Fact]
    public void ACreateWizard_DrawsAStepsList_DoneCurrentAndUpcoming()
    {
        var cut = RenderShell(step: 3);

        var steps = cut.FindAll(".wiz-steps .wiz-step");
        Assert.Equal(5, steps.Count);
        Assert.Contains("wiz-step--done", steps[0].ClassName);
        Assert.Contains("wiz-step--done", steps[1].ClassName);
        Assert.Equal("✓", steps[0].QuerySelector(".wiz-step-n")!.TextContent);
        Assert.Equal("step", steps[2].GetAttribute("aria-current"));
        Assert.Contains("wiz-step--on", steps[2].ClassName);
        Assert.Equal("4", steps[3].QuerySelector(".wiz-step-n")!.TextContent);
        Assert.Equal("Хто й скільки", steps[3].QuerySelector(".wiz-step-t")!.TextContent);
    }

    [Fact]
    public async Task ATapOnAStepInTheList_RaisesTheRequest_AndDoesNotMoveTheStep()
    {
        var requested = 0;
        var cut = RenderShell(step: 2, onStepRequested: EventCallback.Factory.Create<int>(this, n => requested = n));

        await cut.InvokeAsync(() => cut.FindAll(".wiz-steps .wiz-step")[3].Click());

        Assert.Equal(4, requested);
        Assert.Contains("2 of 5", cut.Find(".wiz-eyebrow").TextContent);
    }

    [Fact]
    public void AnEditWizard_HasNoStepsList()
    {
        var cut = RenderShell(WizardMode.EditStep, step: 2, title: "Ранкова");

        Assert.Empty(cut.FindAll(".wiz-steps"));
    }

    // The live card is the page's own; the shell gives it a place only when it is given one (and only in a create wizard).
    [Fact]
    public void ThePreview_IsDrawnOnlyWhenTheCallerGivesOne()
    {
        var without = RenderShell(step: 1);
        Assert.Empty(without.FindAll(".wiz-preview"));

        var with = Render<FlowWizardShell>(p => p
            .Add(c => c.Step, 1).Add(c => c.StepTitles, Titles).Add(c => c.Eyebrow, "Нове заняття")
            .Add(c => c.Preview, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"card\">card</div>")))
            .Add(c => c.OnNext, EventCallback.Factory.Create(this, () => { })).Add(c => c.OnBack, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnCancel, EventCallback.Factory.Create(this, () => { })).Add(c => c.OnDraft, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.OnFinish, EventCallback.Factory.Create(this, () => { })).Add(c => c.OnSave, EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.ChildContent, Body));

        Assert.Single(with.FindAll(".wiz-preview .card"));
        Assert.Contains("wiz--preview", with.Find(".wiz").ClassName);
    }

    [Fact]
    public void CreateStep1_OffersCancel_Draft_Next()
    {
        RenderShell(step: 1);

        Assert.Equal(["Cancel", "Draft", "Next"], KeyLabels());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void CreateMiddleSteps_OfferBack_Draft_Next(int step)
    {
        RenderShell(step: step);

        Assert.Equal(["Back", "Draft", "Next"], KeyLabels());
    }

    [Fact]
    public void CreateLastStep_OffersBack_Draft_AndTheFinishLabel()
    {
        RenderShell(step: 5, finish: "Створити заняття");

        Assert.Equal(["Back", "Draft", "Створити заняття"], KeyLabels());
    }

    // D17-Q4 (owner, 2026-10-17 20:10): step 3 with the week's online quota taken says «Активувати Pro» on the forward key — and nothing else on the dock changes.
    [Fact]
    public void ANextLabel_ReplacesTheForwardKeyOnAMiddleStep_AndOnlyThat()
    {
        RenderShell(step: 3, nextLabel: "Активувати Pro");

        Assert.Equal(["Back", "Draft", "Активувати Pro"], KeyLabels());
        Assert.Equal(DockKeyKind.Primary, Dock.Current!.Keys![2].Kind);
    }

    [Fact]
    public void ANextLabel_DoesNotReachTheLastStep_WhichKeepsItsFinishKey()
    {
        RenderShell(step: 5, nextLabel: "Активувати Pro", finish: "Створити заняття");

        Assert.Equal(["Back", "Draft", "Створити заняття"], KeyLabels());
    }

    [Fact]
    public void CreateLastStep_WithNoFinishLabel_SaysCreate()
    {
        RenderShell(step: 5);

        Assert.Equal("Create", KeyLabels()[2]);
    }

    // D13-W3: «Чернетка» is on every create step — and only there.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Draft_IsOnEveryCreateStep(int step)
    {
        RenderShell(step: step);

        Assert.Contains("Draft", KeyLabels());
    }

    // The premises wizard's boards (NewSpace … NewSpace5) draw no «Чернетка»; the event wizard keeps it.
    [Fact]
    public void ShowDraftFalse_DropsOnlyTheDraftKey()
    {
        Render<FlowWizardShell>(p => p
            .Add(c => c.Step, 2).Add(c => c.StepTitles, Titles).Add(c => c.Eyebrow, "Нове приміщення")
            .Add(c => c.ShowDraft, false).Add(c => c.ChildContent, Body));

        Assert.Equal(["Back", "Next"], KeyLabels());
    }

    // NewSpaceQuota / D28-Q2: over the limit the last step is «Назад» · «Без оренди» · «Активувати Pro» (the main key) — no «Чернетка».
    [Fact]
    public async Task ALastStepWithADeclineLabel_IsTheDeclineKeyAndTheFinishKey()
    {
        var declined = 0;
        var cut = Render<FlowWizardShell>(p => p
            .Add(c => c.Step, 5).Add(c => c.StepTitles, Titles).Add(c => c.Eyebrow, "Нове приміщення")
            .Add(c => c.FinishLabel, "Activate Pro").Add(c => c.DeclineLabel, "No rent")
            .Add(c => c.OnDecline, EventCallback.Factory.Create(this, () => declined++))
            .Add(c => c.ChildContent, Body));

        Assert.Equal(["Back", "No rent", "Activate Pro"], KeyLabels());
        Assert.Equal(DockKeyKind.Primary, Dock.Current!.Keys![2].Kind);
        await cut.InvokeAsync(() => Dock.Current.Keys[1].OnClick.InvokeAsync());
        Assert.Equal(1, declined);
    }

    [Fact]
    public void ADeclineLabel_IsIgnoredBeforeTheLastStep()
    {
        Render<FlowWizardShell>(p => p
            .Add(c => c.Step, 3).Add(c => c.StepTitles, Titles).Add(c => c.Eyebrow, "Нове приміщення")
            .Add(c => c.DeclineLabel, "No rent").Add(c => c.ChildContent, Body));

        Assert.Equal(["Back", "Draft", "Next"], KeyLabels());
    }

    [Fact]
    public void EditOverview_OffersCancel_Save_AndNoProgressNoDraft()
    {
        var cut = RenderShell(WizardMode.EditOverview, title: "Вечірня віньяса");

        Assert.Equal(["Cancel", "Save"], KeyLabels());
        Assert.Empty(cut.FindAll("[role=progressbar]"));
        Assert.Equal("Вечірня віньяса", cut.Find("h1").TextContent);
        Assert.Equal("Зміна заняття", cut.Find(".wiz-eyebrow").TextContent);
    }

    [Fact]
    public void EditStep_OffersBack_Save_AndNoProgressNoDraft_AndNamesTheThing()
    {
        var cut = RenderShell(WizardMode.EditStep, step: 3, title: "Вечірня віньяса");

        Assert.Equal(["Back", "Save"], KeyLabels());
        Assert.Empty(cut.FindAll("[role=progressbar]"));
        Assert.Equal("Де", cut.Find("h1").TextContent);
        Assert.Equal("Зміна заняття · Вечірня віньяса", cut.Find(".wiz-eyebrow").TextContent);
    }

    [Fact]
    public void TheForwardKey_IsTheLitOne_AndTheOthersAreNot()
    {
        RenderShell(step: 2);

        var keys = Dock.Current!.Keys!;
        Assert.Equal(DockKeyKind.Primary, keys[2].Kind);
        Assert.All(keys.Take(2), k => Assert.Equal(DockKeyKind.Default, k.Kind));
    }

    [Fact]
    public void Progress_FollowsTheStep_WithOneSegmentPerStep_AndMarksTheCurrentOne()
    {
        var cut = RenderShell(step: 3);

        Assert.Empty(cut.FindAll("[role=progressbar]"));
        Assert.Equal(5, cut.FindAll("ol.wiz-progress > li > button.wiz-seg").Count);
        Assert.False(string.IsNullOrWhiteSpace(cut.Find("ol.wiz-progress").GetAttribute("aria-label")));
        var segments = cut.FindAll(".wiz-seg");
        Assert.Equal(5, segments.Count);
        Assert.Equal("step", segments[2].GetAttribute("aria-current"));
        Assert.All(segments.Where((_, i) => i != 2), s => Assert.Null(s.GetAttribute("aria-current")));
        Assert.Equal(2, cut.FindAll(".wiz-seg--done").Count);
    }

    [Fact]
    public void EyebrowSaysTheStep_AndTheTitleIsTheStepsOwn()
    {
        var cut = RenderShell(step: 2);

        Assert.Equal("Нове заняття · step 2 of 5", cut.Find(".wiz-eyebrow").TextContent);
        Assert.Equal("Коли", cut.Find("h1").TextContent);
    }

    // D13-W2 — a tap on a segment asks to go; the shell does not go by itself (the page may validate or save the draft first).
    [Fact]
    public async Task TappingASegment_RaisesTheRequest_AndDoesNotMoveTheStep()
    {
        int? requested = null;
        var cut = RenderShell(step: 2, onStepRequested: EventCallback.Factory.Create<int>(this, n => requested = n));

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[4].Click());

        Assert.Equal(5, requested);
        Assert.Equal("step", cut.FindAll(".wiz-seg")[1].GetAttribute("aria-current"));
    }

    // A forward key that is not ready stays in the dock (never silently gone) — the page says what is missing when it is pressed.
    [Fact]
    public void ANotReadyForwardKey_StaysInTheDock_Disabled()
    {
        RenderShell(step: 2, canNext: false);

        var next = Dock.Current!.Keys![2];
        Assert.Equal("Next", next.Label);
        Assert.False(next.Enabled);
    }

    [Fact]
    public async Task PressingNext_RaisesOnNextOnce_AndKeepsEveryKeyOffWhileItRuns()
    {
        var release = new TaskCompletionSource();
        var calls = 0;
        var cut = RenderShell(step: 2, onNext: EventCallback.Factory.Create(this, async () => { calls++; if (calls == 1) await release.Task; }));

        // A dock key runs on the renderer's dispatcher, as FlowDock's own click handler does.
        var press = cut.InvokeAsync(() => Dock.Current!.Keys![2].OnClick.InvokeAsync());
        Assert.Equal(1, calls);
        Assert.All(Dock.Current!.Keys!, k => Assert.False(k.Enabled));

        // A second press while the first is running does not run it again. (Only the first call blocks, so a broken guard fails this assert instead of hanging the run.)
        await cut.InvokeAsync(() => Dock.Current.Keys![2].OnClick.InvokeAsync());
        Assert.Equal(1, calls);

        release.SetResult();
        await press;
        Assert.Equal(1, calls);
        Assert.All(Dock.Current!.Keys!, k => Assert.True(k.Enabled));
    }

    [Fact]
    public void ChangingTheStep_PublishesTheNewKeys()
    {
        var cut = RenderShell(step: 1);
        Assert.Equal("Cancel", KeyLabels()[0]);

        cut.Render(p => p.Add(c => c.Step, 2));

        Assert.Equal("Back", KeyLabels()[0]);
    }

    [Fact]
    public async Task Disposing_ReleasesTheDock()
    {
        RenderShell(step: 1);
        Assert.True(Dock.ContextActive);

        await DisposeComponentsAsync();

        Assert.False(Dock.ContextActive);
    }
}
