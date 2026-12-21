using System.Linq;
using System.Text.RegularExpressions;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace FlowOS.Tests.Component;

// F3c — the master-detail layout primitive (page-canon §2). Layout is CSS-driven; these assert the
// structural contract the CSS hooks onto.
public sealed class FlowMasterDetailTests : FlowOSTestContext
{
    [Fact]
    public void RendersBothSlots()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"m\">master</div>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<div class=\"d\">detail</div>"))));

        Assert.Contains("fmd-master", cut.Markup);
        Assert.Contains("fmd-detail", cut.Markup);
        Assert.Contains("master", cut.Markup);
        Assert.Contains("detail", cut.Markup);
    }

    [Fact]
    public void DetailOpen_AddsSwapClass()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<span>d</span>")))
            .Add(p => p.DetailOpen, true));

        Assert.Contains("fmd-detail-open", cut.Markup);
    }

    [Fact]
    public void NoDetail_RendersMasterOnly()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>"))));

        Assert.Contains("fmd-master", cut.Markup);
        Assert.DoesNotContain("fmd-detail\"", cut.Markup);
    }

    // #2419 — the sheet must be pinned to the true viewport edge (not an ancestor's inset box) and
    // slide up on entrance, rather than a hard display:none→flex toggle with no motion at all.
    // #2467 — the parent→child rules MUST use the child combinator. §6b requires this component to NEST
    // (the create-menu is a second-level drill-in inside the feed's own master-detail), and a DESCENDANT
    // selector reaches past one instance into another: a closed outer feed (`.fmd:not(.fmd-detail-open)`)
    // matched the nested menu's `.fmd-detail` and set `display:none` on it, so the create-menu opened
    // INVISIBLY on wide — the DOM said open, the screen showed nothing. Unit tests could not see it (they
    // assert markup, not layout); the live check did. If a descendant selector returns, so does the bug.
    [Theory]
    [InlineData(".fmd:not(.fmd-detail-open)", ".fmd-detail")]
    [InlineData(".fmd.fmd-detail-open", ".fmd-master")]
    [InlineData(".fmd--sheet.fmd-detail-open", ".fmd-master")]
    [InlineData(".fmd--sheet.fmd-detail-open", ".fmd-detail")]
    [InlineData(".fmd:not(.fmd-detail-open)", ".fmd-master")]
    public void ParentChildRules_UseTheChildCombinator_SoNestingSurvives(string parent, string child)
    {
        var css = ReadCss();

        Assert.DoesNotContain($"{parent} {child}", css);
        Assert.Contains($"{parent} > {child}", css);
    }

    [Fact]
    public void SheetDetail_IsFixedAndFlushToTheViewportEdge()
    {
        var css = ReadCss();
        var rule = ExtractRuleBlock(css, ".fmd--sheet.fmd-detail-open > .fmd-detail");

        Assert.Contains("position: fixed", rule);
        Assert.Contains("left: 0", rule);
        Assert.Contains("right: 0", rule);
        Assert.Contains("bottom: 0", rule);
    }

    [Fact]
    public void SheetDetail_HasAnEntranceAnimation_ThatRespectsReducedMotion()
    {
        var css = ReadCss();
        var rule = ExtractRuleBlock(css, ".fmd--sheet.fmd-detail-open > .fmd-detail");

        Assert.Contains("animation:", rule);
        Assert.Contains("@keyframes fmd-sheet-in", css);
        Assert.Contains("prefers-reduced-motion", css);
    }

    // #3300 — on wide, the detail pane must scroll its OWN content. The shell clamps to viewport height
    // + overflow:hidden when a detail is open, so a detail taller than the viewport (the client card's
    // private note + edit block ran past the bottom, unreachable) was clipped with no scroll. The narrow
    // sheet already owns its scroll (SheetDetail_* above); this pins the wide counterpart. Unit tests
    // can't see the clip (they assert CSS text, not layout) — this guards the declaration that fixes it.
    [Fact]
    public void WideDetailPane_OwnsItsOwnScroll()
    {
        var css = ReadCss();

        // The wide master-detail pane is the `.fmd-detail` rule carrying `flex: 0 0 min(520px, …)` (the boards' width, #8475) — distinct from the
        // base rule (min-width only) and the fixed narrow sheet (`> .fmd-detail`, position:fixed).
        var wide = Regex.Matches(css, @"\.fmd-detail\s*\{(?<body>[^}]*)\}")
            .Select(m => m.Groups["body"].Value)
            .Single(b => b.Contains("flex: 0 0 min(520px"));

        Assert.Contains("overflow-y: auto", wide);
        Assert.Contains("min-height: 0", wide);
    }

    // #8475 — with the rail on, an open detail is a side panel 16 px from the top, right and bottom of the
    // window (DeskActual, DeskBooked, DeskStudents, DeskCalMonthDetail), and the list keeps the rest of the row.
    [Fact]
    public void RailOn_DetailIsAFixedPanelSixteenPixelsFromTheWindowEdges()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web.UI", "Components", "Layout", "MainLayout.razor.css");
        var css = File.ReadAllText(path);

        var panel = Regex.Match(css,
            @"\.flow-shell--rail ::deep \.fmd\.fmd-detail-open\.fmd-detail-open > \.fmd-detail\s*\{(?<body>[^}]*)\}");
        Assert.True(panel.Success, "rail-on fixed side-panel rule not found in MainLayout.razor.css");
        var body = panel.Groups["body"].Value;
        Assert.Contains("position: fixed", body);
        Assert.Contains("top: 16px", body);
        Assert.Contains("right: 16px", body);
        Assert.Contains("bottom: 16px", body);
        Assert.Contains("width: 520px", body);

        Assert.Matches(@"\.flow-shell--rail ::deep \.fmd\.fmd-detail-open\s*\{[^}]*padding-right: 536px", css);
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(),
            "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowMasterDetail.razor.css");
        Assert.True(File.Exists(path), $"FlowMasterDetail.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in FlowMasterDetail.razor.css");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    // D41-F4 (#7613) — the panel's focus follows its closed → open and open → closed transitions only.
    private IRenderedComponent<FlowMasterDetail> RenderPanel(bool open) => Render<FlowMasterDetail>(ps => ps
        .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<button>row</button>")))
        .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<h2>Title</h2>")))
        .Add(p => p.DetailOpen, open));

    [Fact]
    public void OpeningThePanel_HandsTheFocusModuleThePanel_AndClosingItReleasesTheSameToken()
    {
        var module = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("open", _ => true).SetVoidResult();
        module.SetupVoid("close", _ => true).SetVoidResult();
        var cut = RenderPanel(open: false);
        Assert.Empty(module.Invocations["open"]);

        cut.Render(ps => ps.Add(p => p.DetailOpen, true));
        cut.WaitForState(() => module.Invocations["open"].Count == 1);
        var token = module.Invocations["open"].Single().Arguments[0];

        cut.Render(ps => ps.Add(p => p.DetailOpen, false));
        cut.WaitForState(() => module.Invocations["close"].Count == 1);

        Assert.Equal(token, module.Invocations["close"].Single().Arguments[0]);
    }

    [Fact]
    public void APanelThatArrivesAlreadyOpen_LeavesTheFocusWhereTheNewPageHadPutIt()
    {
        var module = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("open", _ => true).SetVoidResult();
        module.SetupVoid("close", _ => true).SetVoidResult();

        RenderPanel(open: true);

        Assert.Empty(module.Invocations["open"]);
    }

    [Fact]
    public void ChoosingAnotherRowWhileThePanelIsOpen_DoesNotMoveTheFocus()
    {
        var module = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("open", _ => true).SetVoidResult();
        module.SetupVoid("close", _ => true).SetVoidResult();
        var cut = RenderPanel(open: false);
        cut.Render(ps => ps.Add(p => p.DetailOpen, true));
        cut.WaitForState(() => module.Invocations["open"].Count == 1);

        // The caller re-renders the open panel with another selection's content: no second open().
        cut.Render(ps => ps.Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<h2>Another</h2>"))));

        Assert.Single(module.Invocations["open"]);
    }

    // #11240 — an Escape the page answers by stepping back INSIDE the open panel (the pay choice → the class) takes the focused row out of the page: the panel asks the browser to put the focus back in it.
    // An Escape that closes the panel leaves that to the close path, which returns the focus to the row that opened it.
    [Fact]
    public void AnEscapeThatLeavesThePanelOpen_PutsTheFocusBackInsideIt()
    {
        var module = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("open", _ => true).SetVoidResult();
        module.SetupVoid("close", _ => true).SetVoidResult();
        module.SetupVoid("keepInside", _ => true).SetVoidResult();
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<span>d</span>")))
            .Add(p => p.Sheet, true)
            .Add(p => p.DetailOpen, true)
            .Add(p => p.OnDismiss, EventCallback.Factory.Create(this, () => { })));

        cut.Find(".fmd-detail").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForAssertion(() => Assert.Single(module.Invocations["keepInside"]));
    }

    [Fact]
    public void AnEscapeThatClosesThePanel_DoesNotAskForTheFocusInside()
    {
        var module = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        module.SetupVoid("open", _ => true).SetVoidResult();
        module.SetupVoid("close", _ => true).SetVoidResult();
        module.SetupVoid("keepInside", _ => true).SetVoidResult();
        IRenderedComponent<FlowMasterDetail>? cut = null;
        cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<span>d</span>")))
            .Add(p => p.Sheet, true)
            .Add(p => p.DetailOpen, true)
            .Add(p => p.OnDismiss, EventCallback.Factory.Create(this, () =>
                cut!.Render(x => x.Add(p => p.DetailOpen, false)))));

        cut.Find(".fmd-detail").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        cut.WaitForState(() => module.Invocations["close"].Count == 1);
        Assert.Empty(module.Invocations["keepInside"]);
    }

    // #9556 (D52-K1): a tablet has no Esc, so a panel that can be dismissed always carries its own ✕ in the head.
    [Fact]
    public void ADismissiblePanel_CarriesAClosingX_ThatReportsTheDismissal()
    {
        var dismissed = 0;
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<span>d</span>")))
            .Add(p => p.Sheet, true)
            .Add(p => p.DetailOpen, true)
            .Add(p => p.OnDismiss, EventCallback.Factory.Create(this, () => dismissed++)));

        cut.Find("button.fmd-close").Click();

        Assert.Equal(1, dismissed);
    }

    [Fact]
    public void APanelWithNoWayToDismissIt_DrawsNoX()
    {
        var cut = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, (RenderFragment)(b => b.AddMarkupContent(0, "<span>m</span>")))
            .Add(p => p.Detail, (RenderFragment)(b => b.AddMarkupContent(0, "<span>d</span>")))
            .Add(p => p.DetailOpen, true));

        Assert.Empty(cut.FindAll("button.fmd-close"));
    }

    // #9556 — a tap on the scrim of a side sheet reports the dismissal; only a surface that asks for it (Scrim) gets one.
    [Fact]
    public void TheScrim_IsDrawnOnlyOnRequest_AndAClickOnItDismissesThePanel()
    {
        var dismissed = 0;
        RenderFragment master = b => b.AddMarkupContent(0, "<span>m</span>");
        RenderFragment detail = b => b.AddMarkupContent(0, "<span>d</span>");

        var without = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, master).Add(p => p.Detail, detail)
            .Add(p => p.Sheet, true).Add(p => p.DetailOpen, true)
            .Add(p => p.OnDismiss, EventCallback.Factory.Create(this, () => dismissed++)));
        Assert.Empty(without.FindAll("div.fmd-scrim"));

        var with = Render<FlowMasterDetail>(ps => ps
            .Add(p => p.Master, master).Add(p => p.Detail, detail)
            .Add(p => p.Sheet, true).Add(p => p.Scrim, true).Add(p => p.DetailOpen, true)
            .Add(p => p.OnDismiss, EventCallback.Factory.Create(this, () => dismissed++)));
        with.Find("div.fmd-scrim").Click();

        Assert.Equal(1, dismissed);
    }
}
