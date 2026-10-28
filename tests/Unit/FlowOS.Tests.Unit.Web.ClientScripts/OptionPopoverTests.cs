// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #7658 — OptionPicker's desktop popover: the SHIPPED `option-popover.js` executed against a minimal DOM stub.
///
/// What this covers: where the panel goes (under the field, above it when the room below is too short and the room above is
/// longer), that it follows a resize, that a press outside is told to .NET and a press inside is not, which keys' browser
/// defaults are cancelled, and that nothing is left on `window`/`document` after the popover is gone — by token, with no
/// element, and by itself when the element has already left the page. What it cannot: real layout (`getBoundingClientRect`
/// is a number here) — that is the live pass.
public sealed class OptionPopoverTests
{
    private const string Stub = """
        function Listeners() { this.map = {}; this.removed = 0; }
        Listeners.prototype.add = function (t, f, c) { (this.map[t] = this.map[t] || []).push(f); };
        Listeners.prototype.remove = function (t, f, c) { var a = this.map[t] || []; var i = a.indexOf(f); if (i >= 0) { a.splice(i, 1); this.removed++; } };
        Listeners.prototype.count = function (t) { return (this.map[t] || []).length; };
        Listeners.prototype.fire = function (t, e) { (this.map[t] || []).slice().forEach(function (f) { f(e); }); };

        var winL = new Listeners(), docL = new Listeners();
        var window = { innerHeight: 800, matchMedia: function (q) { return { matches: true }; },
            addEventListener: function (t, f, c) { winL.add(t, f, c); }, removeEventListener: function (t, f, c) { winL.remove(t, f, c); } };
        var document = { addEventListener: function (t, f, c) { docL.add(t, f, c); }, removeEventListener: function (t, f, c) { docL.remove(t, f, c); },
            getElementById: function () { return null; } };

        function El(name) { this.name = name; this.isConnected = true; this.style = {}; this.dataset = {}; this.offsetHeight = 420;
            this.rect = { left: 100, top: 300, bottom: 348, width: 600 }; this.kids = []; this.l = new Listeners(); }
        El.prototype.getBoundingClientRect = function () { return this.rect; };
        El.prototype.contains = function (n) { return n === this || this.kids.indexOf(n) >= 0; };
        El.prototype.addEventListener = function (t, f) { this.l.add(t, f); };
        El.prototype.removeEventListener = function (t, f) { this.l.remove(t, f); };

        var trigger = new El('trigger'), panel = new El('panel'), root = new El('root'), inside = new El('inside'), outside = new El('outside');
        root.kids.push(inside);
        var calls = 0, rejected = false;
        var dotnet = { invokeMethodAsync: function () { calls++; return undefined; } };
        function key(k) { var e = { key: k, prevented: false, preventDefault: function () { this.prevented = true; } }; return e; }
        """;

    [Fact]
    public void WithRoomBelow_ThePanelOpensUnderTheField_AtItsLeftAndWidth()
    {
        var js = Load();
        js.Execute("trigger.rect = { left: 100, top: 100, bottom: 148, width: 600 }; place('t', panel, trigger);");

        Assert.Equal("below", js.Evaluate("panel.dataset.placement").AsString());
        Assert.Equal("152px", js.Evaluate("panel.style.top").AsString());
        Assert.Equal("auto", js.Evaluate("panel.style.bottom").AsString());
        Assert.Equal("100px", js.Evaluate("panel.style.left").AsString());
        Assert.Equal("600px", js.Evaluate("panel.style.width").AsString());
    }

    // A fixed box inside a sheet that ends its entrance on `transform: translateY(0)` takes the SHEET as its containing block
    // (measured: a fixed child at (100, 100) drew at (541, 350.5) and was clipped); in the top layer it does not.
    [Fact]
    public void ThePanelIsShownInTheTopLayer_BeforeItIsMeasured()
    {
        var js = Load();
        js.Execute("var order = []; panel.showPopover = function () { order.push('show'); };"
                   + "Object.defineProperty(panel, 'offsetHeight', { get: function () { order.push('measure'); return 420; } });"
                   + "place('t', panel, trigger);");

        Assert.Equal("show,measure", js.Evaluate("order.join(',')").AsString());
    }

    [Fact]
    public void WhereThePopoverApiIsAbsentOrRefuses_ThePanelIsStillPlaced()
    {
        var js = Load();
        js.Execute("panel.showPopover = function () { throw new Error('InvalidStateError'); }; place('t', panel, trigger);");

        Assert.Equal("below", js.Evaluate("panel.dataset.placement").AsString());
        Assert.Equal("352px", js.Evaluate("panel.style.top").AsString());   // 348 + 4

        var plain = Load();
        plain.Execute("place('t', panel, trigger);");   // no showPopover at all
        Assert.Equal("below", plain.Evaluate("panel.dataset.placement").AsString());
    }

    [Fact]
    public void WhenTheRoomBelowIsTooShortAndTheRoomAboveIsLonger_ThePanelOpensAboveTheField()
    {
        var js = Load();
        // 800 high; the field spans 600..648, so 144px below and 592px above; the panel is 420 tall.
        js.Execute("trigger.rect = { left: 100, top: 600, bottom: 648, width: 600 }; place('t', panel, trigger);");

        Assert.Equal("above", js.Evaluate("panel.dataset.placement").AsString());
        Assert.Equal("auto", js.Evaluate("panel.style.top").AsString());
        Assert.Equal("204px", js.Evaluate("panel.style.bottom").AsString()); // 800 - 600 + 4
    }

    [Fact]
    public void WhenNeitherSideFitsTheLongerOneWins_AndWhenBelowIsLongerItStaysBelow()
    {
        var js = Load();
        js.Execute("panel.offsetHeight = 900; trigger.rect = { left: 0, top: 200, bottom: 248, width: 600 }; place('t', panel, trigger);");
        Assert.Equal("below", js.Evaluate("panel.dataset.placement").AsString());   // 544 below vs 192 above

        js.Execute("trigger.rect = { left: 0, top: 560, bottom: 608, width: 600 }; winL.fire('resize', {});");
        Assert.Equal("above", js.Evaluate("panel.dataset.placement").AsString());   // 184 below vs 552 above
    }

    [Fact]
    public void AResizeOrAScroll_PlacesItAgainAgainstTheFieldsNewRect()
    {
        var js = Load();
        js.Execute("trigger.rect = { left: 100, top: 100, bottom: 148, width: 600 }; place('t', panel, trigger);");

        js.Execute("trigger.rect = { left: 140, top: 130, bottom: 178, width: 500 }; winL.fire('scroll', {});");

        Assert.Equal("182px", js.Evaluate("panel.style.top").AsString());
        Assert.Equal("140px", js.Evaluate("panel.style.left").AsString());
        Assert.Equal("500px", js.Evaluate("panel.style.width").AsString());
    }

    [Fact]
    public void Unplace_RemovesBothWindowListeners_ByTokenAlone()
    {
        var js = Load();
        js.Execute("place('t', panel, trigger);");
        Assert.Equal(1, js.Evaluate("winL.count('resize')").AsNumber());
        Assert.Equal(1, js.Evaluate("winL.count('scroll')").AsNumber());

        js.Execute("unplace('t');");

        Assert.Equal(0, js.Evaluate("winL.count('resize')").AsNumber());
        Assert.Equal(0, js.Evaluate("winL.count('scroll')").AsNumber());
    }

    [Fact]
    public void APanelThatLeftThePage_UnplacesItselfOnTheNextEvent_WithoutAnyTeardownCall()
    {
        var js = Load();
        js.Execute("place('t', panel, trigger); panel.isConnected = false; winL.fire('resize', {});");

        Assert.Equal(0, js.Evaluate("winL.count('resize')").AsNumber());
        Assert.Equal(0, js.Evaluate("winL.count('scroll')").AsNumber());
    }

    [Fact]
    public void APressOutside_IsToldToDotNet_AndAPressInsideIsNot()
    {
        var js = Load();
        js.Execute("watchOutside('t', root, dotnet);");

        js.Execute("docL.fire('pointerdown', { target: inside });");
        Assert.Equal(0, js.Evaluate("calls").AsNumber());

        js.Execute("docL.fire('pointerdown', { target: outside });");
        Assert.Equal(1, js.Evaluate("calls").AsNumber());
    }

    [Fact]
    public void UnwatchOutside_NeedsOnlyTheToken_AndTheNextPressIsNotHeard()
    {
        var js = Load();
        js.Execute("watchOutside('t', root, dotnet);");

        js.Execute("unwatchOutside('t'); docL.fire('pointerdown', { target: outside });");

        Assert.Equal(0, js.Evaluate("docL.count('pointerdown')").AsNumber());
        Assert.Equal(0, js.Evaluate("calls").AsNumber());
    }

    [Fact]
    public void AnAnchorThatLeftThePage_StopsWatchingOnTheNextPress_AndNeverCallsTheDisposedObject()
    {
        var js = Load();
        js.Execute("watchOutside('t', root, dotnet); root.isConnected = false; docL.fire('pointerdown', { target: outside });");

        Assert.Equal(0, js.Evaluate("calls").AsNumber());
        Assert.Equal(0, js.Evaluate("docL.count('pointerdown')").AsNumber());
    }

    [Fact]
    public void WatchingTwiceUnderOneToken_LeavesOneListener()
    {
        var js = Load();
        js.Execute("watchOutside('t', root, dotnet); watchOutside('t', root, dotnet);");

        Assert.Equal(1, js.Evaluate("docL.count('pointerdown')").AsNumber());
    }

    [Fact]
    public void GuardKeys_CancelsTheBrowserDefaultOfTheNamedKeysOnly_AndNeverTab()
    {
        var js = Load();
        js.Execute("guardKeys(trigger, ['ArrowDown', 'Enter']);");

        Assert.True(Fire(js, "ArrowDown"));
        Assert.True(Fire(js, "Enter"));
        Assert.False(Fire(js, "ArrowUp"));
        Assert.False(Fire(js, "Tab"));
    }

    [Fact]
    public void GuardingAgain_ReplacesTheEarlierGuard_InsteadOfStackingAnother()
    {
        var js = Load();
        js.Execute("guardKeys(trigger, ['ArrowDown']); guardKeys(trigger, ['Home']);");

        Assert.Equal(1, js.Evaluate("trigger.l.count('keydown')").AsNumber());
        Assert.False(Fire(js, "ArrowDown"));
        Assert.True(Fire(js, "Home"));
    }

    [Fact]
    public void IsDesktop_AsksTheSheetsOwn600pxLine()
    {
        var js = Load();
        js.Execute("var asked = ''; window.matchMedia = function (q) { asked = q; return { matches: true }; };");

        Assert.True(js.Evaluate("isDesktop()").AsBoolean());
        Assert.Equal("(min-width: 600px)", js.Evaluate("asked").AsString());

        js.Execute("window.matchMedia = function () { return { matches: false }; };");
        Assert.False(js.Evaluate("isDesktop()").AsBoolean());
        js.Execute("window.matchMedia = undefined;");
        Assert.False(js.Evaluate("isDesktop()").AsBoolean());
    }

    private static bool Fire(Engine js, string key)
    {
        js.Execute($"var ev = key('{key}'); trigger.l.fire('keydown', ev);");
        return js.Evaluate("ev.prevented").AsBoolean();
    }

    private static Engine Load()
    {
        var engine = new Engine();
        // The shipped file is an ES module; Jint runs it as a script, so its exports are made plain functions.
        engine.Execute(Stub + ReadShipped().Replace("export function", "function"));
        return engine;
    }

    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/option-popover.js";
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}");
    }
}
