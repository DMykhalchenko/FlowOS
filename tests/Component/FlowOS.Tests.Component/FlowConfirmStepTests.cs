using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D41-F6a (#7752) — the confirmation step. The dock keys are what the user presses, so they are read off the dock state
// the step enters; where the FOCUS goes is js/confirm-step.js and is covered by ConfirmStepFocusTests (Jint) — here only
// that the component tells it the right thing.
public sealed class FlowConfirmStepTests : FlowOSTestContext
{
    private const string ModuleUrl = "./js/confirm-step.js?v=";

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();
    private ShellNotices Notices => Services.GetRequiredService<ShellNotices>();

    // The context already stubs the module; asking again hands back a fresh handler, so the two calls are stubbed here
    // and the invocations are read off the handler this test owns.
    private BunitJSModuleInterop Module()
    {
        var module = JSInterop.SetupModule($"{ModuleUrl}{FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("enter", _ => true).SetVoidResult();
        module.SetupVoid("leave", _ => true).SetVoidResult();
        return module;
    }

    private int _confirmed;
    private int _backed;
    private bool _outcome = true;

    private IRenderedComponent<FlowConfirmStep> Step(
        bool withRequired = false, bool requiredDone = false, string? notice = null, string? hint = "Choose a reason")
        => Render<FlowConfirmStep>(ps =>
        {
            ps.Add(p => p.Question, "Cancel the class?")
              .Add(p => p.ConfirmLabel, "Cancel the class")
              .Add(p => p.DoneAnnouncement, "Class cancelled")
              .Add(p => p.OnConfirm, () => { _confirmed++; return Task.FromResult(_outcome); })
              .Add(p => p.OnBack, EventCallback.Factory.Create(this, () => { _backed++; }))
              .Add(p => p.Notice, notice);
            if (withRequired)
            {
                ps.Add(p => p.RequiredStep, (RenderFragment)(b => b.AddMarkupContent(0, "<input class=\"reason\" />")))
                  .Add(p => p.RequiredDone, requiredDone)
                  .Add(p => p.RequiredHint, hint);
            }
        });

    private DockKey Back => Dock.Current!.Keys![0];
    private DockKey Confirm => Dock.Current!.Keys![1];

    [Fact]
    public void TheDockIsBackAndTheDestructiveKey_InThatOrder()
    {
        var cut = Step();

        Assert.Equal(2, Dock.Current!.Keys!.Count);
        Assert.Equal(DockRoles.Back, Back.Role);
        Assert.Equal(DockKeyKind.Default, Back.Kind);
        Assert.Equal(DockRoles.Confirm, Confirm.Role);
        Assert.Equal(DockKeyKind.Danger, Confirm.Kind);
        Assert.Equal("Cancel the class", Confirm.Label);
    }

    [Fact]
    public void WithoutARequiredStep_TheDestructiveKeyIsAvailable()
    {
        var cut = Step();

        Assert.True(Confirm.Enabled);
    }

    [Fact]
    public void WithARequiredStepNotDone_TheDestructiveKeyIsUnavailable_AndTheReasonIsInWords()
    {
        var cut = Step(withRequired: true, requiredDone: false);

        Assert.False(Confirm.Enabled);
        Assert.Contains("Choose a reason", cut.Find(".fcs-hint").TextContent);
        Assert.True(Back.Enabled);
    }

    [Fact]
    public void WhenTheRequiredStepIsDone_TheKeyBecomesAvailable_AndTheHintGoes()
    {
        var cut = Step(withRequired: true, requiredDone: false);
        Assert.False(Confirm.Enabled);

        cut.Render(ps => ps.Add(p => p.RequiredDone, true));

        Assert.True(Confirm.Enabled);
        Assert.Empty(cut.FindAll(".fcs-hint"));
    }

    [Fact]
    public async Task APressOnAnUnavailableDestructiveKey_ConfirmsNothing()
    {
        var cut = Step(withRequired: true, requiredDone: false);

        await cut.InvokeAsync(() => Confirm.OnClick.InvokeAsync());

        Assert.Equal(0, _confirmed);
    }

    [Fact]
    public void RenderingTheStep_ConfirmsNothing_AndItIsNotTheFirstKey()
    {
        var cut = Step();

        // The destructive key follows «Назад», and nothing was pressed by arriving.
        Assert.Equal(0, _confirmed);
        Assert.Equal(DockRoles.Back, Dock.Current!.Keys![0].Role);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnEntry_TheBrowserIsToldWhetherThereIsARequiredStep(bool withRequired)
    {
        var module = Module();
        var cut = Step(withRequired: withRequired);

        var enter = Assert.Single(module.Invocations["enter"]);
        Assert.Equal(withRequired, enter.Arguments[2]);
    }

    [Fact]
    public async Task Confirm_WhenDone_AnnouncesPolitely()
    {
        var cut = Step();

        await cut.InvokeAsync(() => Confirm.OnClick.InvokeAsync());

        Assert.Equal(1, _confirmed);
        Assert.Equal("Class cancelled", Notices.Announcement);
    }

    [Fact]
    public async Task Confirm_WhenThePageRefused_AnnouncesNothing_AndTheKeyComesBack()
    {
        _outcome = false;
        var cut = Step();

        await cut.InvokeAsync(() => Confirm.OnClick.InvokeAsync());

        Assert.Equal(1, _confirmed);
        Assert.Null(Notices.Announcement);
        Assert.True(Confirm.Enabled);
    }

    // QA on #7758: a disabled button drops the focus to the document, and after a refusal nobody puts it back. So the key
    // is not disabled while the action runs — the second press is refused by the component, not by the attribute.
    [Fact]
    public async Task WhileTheActionRuns_TheDestructiveKeyStaysEnabled_AndASecondPressIsRefused()
    {
        var gate = new TaskCompletionSource<bool>();
        var cut = Render<FlowConfirmStep>(ps => ps
            .Add(p => p.Question, "Cancel the class?")
            .Add(p => p.ConfirmLabel, "Cancel the class")
            .Add(p => p.OnConfirm, () => { _confirmed++; return gate.Task; })
            .Add(p => p.OnBack, EventCallback.Factory.Create(this, () => { })));

        var first = cut.InvokeAsync(() => Confirm.OnClick.InvokeAsync());
        Assert.True(Confirm.Enabled);
        await cut.InvokeAsync(() => Confirm.OnClick.InvokeAsync());

        gate.SetResult(false);
        await first;
        Assert.Equal(1, _confirmed);
        Assert.True(Confirm.Enabled);
    }

    [Fact]
    public async Task Back_AsksThePageToLeaveTheStep()
    {
        var cut = Step();

        await cut.InvokeAsync(() => Back.OnClick.InvokeAsync());

        Assert.Equal(1, _backed);
        Assert.Equal(0, _confirmed);
    }

    [Fact]
    public async Task Escape_IsBack()
    {
        var cut = Step();

        await cut.InvokeAsync(() => cut.Instance.EscapePressed());

        Assert.Equal(1, _backed);
    }

    [Fact]
    public async Task LeavingByBack_TellsTheBrowserToReturnTheFocusToTheOpener()
    {
        var module = Module();
        var cut = Step();
        await cut.InvokeAsync(() => Back.OnClick.InvokeAsync());

        await DisposeComponentsAsync();

        var leave = Assert.Single(module.Invocations["leave"]);
        Assert.Equal(true, leave.Arguments[1]);
    }

    [Fact]
    public async Task LeavingBySuccess_LeavesTheFocusToTheSheetsOwnClose()
    {
        var module = Module();
        var cut = Step();
        await cut.InvokeAsync(() => Confirm.OnClick.InvokeAsync());

        await DisposeComponentsAsync();

        var leave = Assert.Single(module.Invocations["leave"]);
        Assert.Equal(false, leave.Arguments[1]);
    }

    [Fact]
    public async Task Disposing_GivesTheDockBack()
    {
        var cut = Step();
        Assert.True(Dock.ContextActive);

        await DisposeComponentsAsync();

        Assert.False(Dock.ContextActive);
    }

    [Fact]
    public async Task Disposing_DoesNotClobberTheDockThePageEnteredMeanwhile()
    {
        var cut = Step();
        var pagesOwn = new DockContext(EventCallback.Empty, string.Empty, () => { }, string.Empty, Keys: []);
        Dock.Enter(pagesOwn);

        await DisposeComponentsAsync();

        Assert.Same(pagesOwn, Dock.Current);
    }

    [Fact]
    public void ANotice_IsAnAlert()
    {
        var cut = Step(notice: "Something went wrong");

        Assert.Equal("alert", cut.Find(".flow-inline-message").GetAttribute("role"));
    }
}
