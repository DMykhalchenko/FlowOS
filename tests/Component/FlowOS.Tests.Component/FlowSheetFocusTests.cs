// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// #7613 — D41-F3: a modal sheet takes the focus to its title, keeps Tab inside and gives the focus back on close.
// The behaviour lives in js/sheet-focus.js (covered by SheetFocusTests against the shipped file); what is pinned HERE is
// that the panel hands the module the right element and title id, and lets go of it on close.
public sealed class FlowSheetFocusTests : FlowOSTestContext
{
    private readonly BunitJSModuleInterop _focus;

    public FlowSheetFocusTests()
    {
        _focus = JSInterop.SetupModule($"./js/sheet-focus.js?v={AssetVersion.Current}");
        _focus.SetupVoid("attach", _ => true).SetVoidResult();
        _focus.SetupVoid("detach", _ => true).SetVoidResult();
    }

    private IRenderedComponent<FlowSheetPanel> RenderPanel(string? labelledBy) => Render<FlowSheetPanel>(p => p
        .Add(c => c.Label, "Test sheet")
        .Add(c => c.LabelledBy, labelledBy)
        .Add(c => c.OnClose, () => Task.CompletedTask)
        .AddChildContent("<h2 id=\"ttl\">Title</h2><button>Go</button>"));

    [Fact]
    public void OpeningASheet_AttachesTheFocusModule_WithTheTitleId()
    {
        var cut = RenderPanel("ttl");

        cut.WaitForState(() => _focus.Invocations["attach"].Count == 1);
        var args = _focus.Invocations["attach"].Single().Arguments;
        Assert.Equal(2, args.Count);
        Assert.Equal("ttl", args[1]);
    }

    [Fact]
    public void ASheetWithoutATitleId_AttachesWithNull_SoTheDialogItselfTakesTheFocus()
    {
        var cut = RenderPanel(null);

        cut.WaitForState(() => _focus.Invocations["attach"].Count == 1);
        Assert.Null(_focus.Invocations["attach"].Single().Arguments[1]);
    }

    [Fact]
    public void ClosingASheet_DetachesTheFocusModule_WhichReturnsTheFocusToTheOpener()
    {
        var cut = RenderPanel("ttl");
        cut.WaitForState(() => _focus.Invocations["attach"].Count == 1);
        Assert.Empty(_focus.Invocations["detach"]);

        // The call is recorded when DisposeAsync STARTS. It is not awaited: the sheet-swipe module's detach, which
        // DisposeAsync awaits next, is set up once in FlowOSTestContext without a result and would hang here.
        _ = cut.Instance.DisposeAsync().AsTask();

        Assert.Single(_focus.Invocations["detach"]);
    }
}
