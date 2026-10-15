// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #7752 — the focus of a confirmation step (D41-F6a), executed as the SHIPPED JavaScript against a minimal DOM stub.
///
/// What this covers: WHERE the focus goes on entry (never the destructive key), what Esc does, and where the focus comes
/// back to. What it cannot: that a real browser honours `focus({ preventScroll })` — that is the live keyboard pass.
public sealed class ConfirmStepFocusTests
{
    private const string Stub = """
        var document = { activeElement: null, listeners: [], dock: {} };
        document.addEventListener = function (type, fn, capture) { document.listeners.push({ type: type, fn: fn, capture: capture }); };
        document.removeEventListener = function (type, fn, capture) {
            document.listeners = document.listeners.filter(function (l) { return !(l.type === type && l.fn === fn && l.capture === capture); });
        };
        document.querySelector = function (sel) {
            var m = /data-dock-role="([^"]+)"/.exec(sel);
            return m ? (document.dock[m[1]] || null) : null;
        };
        var frames = [];
        function requestAnimationFrame(fn) { frames.push(fn); }
        function pump() { var now = frames; frames = []; now.forEach(function (f) { f(); }); }
        function getComputedStyle() { return { visibility: 'visible' }; }

        function El(name) { this.name = name; this.hidden = false; this.disabled = false; this.controls = []; this.required = null; }
        El.prototype.focus = function () { document.activeElement = this; };
        El.prototype.getClientRects = function () { return [1]; };
        El.prototype.querySelector = function () { return this.required; };
        El.prototype.querySelectorAll = function () { return this.controls; };

        var root = new El('root');
        var back = new El('back'), confirm = new El('confirm'), opener = new El('opener');
        document.dock.back = back; document.dock.confirm = confirm;
        var other = new El('other');
        document.activeElement = other;

        var dotNet = { calls: [], invokeMethodAsync: function (n) { this.calls.push(n); } };
        function key(k) {
            var e = { key: k, prevented: false, stopped: false };
            e.preventDefault = function () { e.prevented = true; };
            e.stopPropagation = function () { e.stopped = true; };
            return e;
        }
        function press(k) {
            var e = key(k);
            document.listeners.filter(function (l) { return l.type === 'keydown'; }).forEach(function (l) { l.fn(e); });
            return e;
        }
        """;

    [Fact]
    public void Enter_WithARequiredStep_FocusesItsFirstControl()
    {
        var js = Load();
        js.Execute("""
            var reason = new El('reason'), second = new El('second');
            root.required = new El('slot'); root.required.controls = [reason, second];
            enter(root, dotNet, true);
            """);

        Assert.Equal("reason", Active(js));
    }

    [Fact]
    public void Enter_WithoutARequiredStep_FocusesBack()
    {
        var js = Load();
        js.Execute("enter(root, dotNet, false);");

        Assert.Equal("back", Active(js));
    }

    [Fact]
    public void Enter_NeverFocusesTheDestructiveKey_EvenWhenBackIsNotThere()
    {
        var js = Load();
        js.Execute("document.dock.back = null; enter(root, dotNet, false); for (var i = 0; i < 30; i++) pump();");

        // The positive half is Enter_WithoutARequiredStep_FocusesBack: with «Назад» drawn, the focus moves.
        Assert.Equal("other", Active(js));
    }

    [Fact]
    public void Enter_WaitsForTheDockToBeDrawn()
    {
        var js = Load();
        js.Execute("document.dock.back = null; enter(root, dotNet, false); pump(); pump();");
        Assert.Equal("other", Active(js));

        js.Execute("document.dock.back = back; pump();");
        Assert.Equal("back", Active(js));
    }

    [Fact]
    public void Enter_WithARequiredStepWhoseControlsAreHidden_FallsBackToBack()
    {
        var js = Load();
        js.Execute("""
            var hidden = new El('hidden'); hidden.hidden = true;
            root.required = new El('slot'); root.required.controls = [hidden];
            enter(root, dotNet, true);
            """);

        Assert.Equal("back", Active(js));
    }

    [Fact]
    public void Escape_AsksTheStepToGoBack_AndDoesNotReachTheSheet()
    {
        var js = Load();
        js.Execute("enter(root, dotNet, false); var e = press('Escape');");

        Assert.Equal("EscapePressed", js.Evaluate("dotNet.calls[0]").AsString());
        Assert.True(js.Evaluate("e.prevented && e.stopped").AsBoolean());
        Assert.True(js.Evaluate("document.listeners[0].capture").AsBoolean());
    }

    [Fact]
    public void AnotherKey_IsLeftAlone()
    {
        var js = Load();
        js.Execute("enter(root, dotNet, false); var e = press('Enter');");

        Assert.Equal(0, js.Evaluate("dotNet.calls.length").AsNumber());
        Assert.False(js.Evaluate("e.prevented || e.stopped").AsBoolean());
    }

    [Fact]
    public void Leave_AfterBack_FocusesTheKeyThatOpenedTheStep()
    {
        var js = Load();
        js.Execute("enter(root, dotNet, false); document.dock['confirm-opener'] = opener; leave(root, true); pump();");

        Assert.Equal("opener", Active(js));
    }

    [Fact]
    public void Leave_AfterSuccess_MovesNothing()
    {
        var js = Load();
        js.Execute("enter(root, dotNet, false); document.dock['confirm-opener'] = opener; other.focus(); leave(root, false); for (var i = 0; i < 30; i++) pump();");

        // The sheet's own close (panel-focus.js) places the focus; this module must not race it.
        Assert.Equal("other", Active(js));
    }

    [Fact]
    public void Leave_StopsListeningForEscape()
    {
        var js = Load();
        js.Execute("enter(root, dotNet, false); leave(root, false); press('Escape');");

        Assert.Equal(0, js.Evaluate("dotNet.calls.length").AsNumber());
        Assert.Equal(0, js.Evaluate("document.listeners.length").AsNumber());
    }

    private static string Active(Engine js) => js.Evaluate("document.activeElement.name").AsString();

    private static Engine Load()
    {
        var engine = new Engine();
        // The shipped file is an ES module; Jint runs it as a script, so its exports are made plain functions.
        engine.Execute(Stub + ReadShipped().Replace("export function", "function"));
        return engine;
    }

    /// Walks up from the test binary to the repo root and reads the file the browser is served — not a copy.
    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/confirm-step.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);

            dir = dir.Parent;
        }

        throw new InvalidOperationException($"could not locate {relative} above {AppContext.BaseDirectory}");
    }
}
