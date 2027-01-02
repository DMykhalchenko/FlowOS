// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #14135 — `chat-menu.js`, the SHIPPED file against a minimal DOM stub: which gesture asks a message for its menu, and where a wide screen stands it.
public sealed class ChatMenuScriptTests
{
    private const string Stub = """
        var timers = [];
        function setTimeout(fn) { timers.push(fn); return timers.length; }
        function clearTimeout(id) { if (id) timers[id - 1] = null; }
        function hold() { var now = timers; timers = []; now.forEach(function (f) { if (f) f(); }); }
        function requestAnimationFrame(fn) { fn(); }
        var selected = '';
        var window = { innerWidth: 1000, innerHeight: 800, isWide: false, listeners: {} };
        window.matchMedia = function () { return { matches: window.isWide }; };
        window.getSelection = function () { return selected; };
        window.addEventListener = function (t, f) { window.listeners[t] = f; };
        window.removeEventListener = function (t) { delete window.listeners[t]; };
        var document = { body: {}, listeners: {} };
        document.activeElement = document.body;
        document.addEventListener = function (t, f) { document.listeners[t] = f; };
        document.removeEventListener = function (t) { delete document.listeners[t]; };

        function El(rect) { this.rect = rect || { left: 0, right: 0, bottom: 0 }; this.style = {}; this.isConnected = true; this.dataset = {}; this.inside = []; }
        El.prototype.getBoundingClientRect = function () { return this.rect; };
        El.prototype.focus = function () { document.activeElement = this; };
        El.prototype.contains = function (o) { return o === this || this.inside.indexOf(o) >= 0; };
        El.prototype.querySelectorAll = function () { return this.inside; };
        El.prototype.querySelector = function () { return this.inside[0] || null; };

        var pane = new El(); pane.on = {};
        pane.addEventListener = function (t, f) { pane.on[t] = f; };
        pane.removeEventListener = function (t) { delete pane.on[t]; };
        var root = new El({ left: 940, right: 984, bottom: 60 });
        root.closest = function () { return pane; };

        var message = new El({ left: 100, right: 300, bottom: 200 });
        message.dataset.messageMenu = 'm1';
        message.closest = function (s) { return s === 'a' ? null : message; };
        message.matches = function () { return true; };
        var own = new El(); own.closest = function () { return null; };
        var link = new El(); link.closest = function (s) { return s === 'a' ? link : message; };

        var dotnet = { calls: [], invokeMethodAsync: function () { this.calls.push(Array.prototype.slice.call(arguments).join('|')); return null; } };
        function ev(target, more) {
            var e = { target: target, clientX: 10, clientY: 20, pointerType: 'touch', prevented: false };
            e.preventDefault = function () { e.prevented = true; };
            e.stopPropagation = function () { };
            for (var k in more || {}) e[k] = more[k];
            return e;
        }
        """;

    private static Engine Attached()
    {
        var js = new Engine();
        js.Execute(Stub + ReadShipped().Replace("export function", "function", StringComparison.Ordinal));
        js.Execute("attach('t', root, dotnet);");
        return js;
    }

    private static string Calls(Engine js) => js.Evaluate("dotnet.calls.join(';')").AsString();

    [Fact]
    public void ALongPressOfAFinger_AsksForTheMenuOnce_ThoughAndroidRaisesItsOwnMenuToo()
    {
        var js = Attached();
        js.Execute("pane.on.pointerdown(ev(message)); hold(); var own_ = ev(message); pane.on.contextmenu(own_);");

        Assert.Equal("OpenMessageMenu|m1|false|10|20", Calls(js));
        Assert.True(js.Evaluate("own_.prevented").AsBoolean());
    }

    [Theory]
    [InlineData("pane.on.pointermove(ev(message, { clientY: 60 }));")]
    [InlineData("pane.on.pointerup(ev(message));")]
    [InlineData("pane.on.pointercancel(ev(message));")]
    public void AScrollOrAShortTouch_AsksForNothing(string before)
    {
        var js = Attached();
        js.Execute("pane.on.pointerdown(ev(message)); " + before + " hold();");

        Assert.Equal(string.Empty, Calls(js));
    }

    // A finger on the card of a class or beside it: Android gives the touch to the card, which is a link, then cancels it and raises its own menu there.
    [Theory]
    [InlineData("touch", "message")]
    [InlineData("touch", "link")]
    [InlineData("", "link")]
    public void AHeldCard_AsksForItsMessage(string pointer, string under)
    {
        var js = Attached();
        js.Execute($"pane.on.pointerdown(ev({under}, {{ pointerType: '{pointer}' }})); var d = ev(link); pane.on.dragstart(d); pane.on.pointercancel(ev({under})); hold(); var c = ev(link); pane.on.contextmenu(c);");

        Assert.Equal("OpenMessageMenu|m1|false|10|20", Calls(js));
        Assert.True(js.Evaluate("c.prevented && d.prevented").AsBoolean());
    }

    // The sheet is up while the finger is still down, so the press of its leaving lands on the backdrop, which closes the sheet.
    [Fact]
    public void TheFingerThatHeldAMessage_PressesNothingWhenItLeaves_AndTheNextPressDoes()
    {
        var js = Attached();
        js.Execute("""
            pane.on.pointerdown(ev(link)); hold(); pane.on.pointerup(ev(link));
            var a = ev(own); window.listeners.click(a); var b = ev(own); window.listeners.click(b);
            """);

        Assert.True(js.Evaluate("a.prevented && !b.prevented").AsBoolean());
    }

    [Fact]
    public void AHoldWhoseFingerPressesNothing_LeavesTheNextPressAlone()
    {
        var js = Attached();
        js.Execute("pane.on.pointerdown(ev(message)); pane.on.contextmenu(ev(message)); hold(); var a = ev(own); window.listeners.click(a);");

        Assert.False(js.Evaluate("a.prevented").AsBoolean());
    }

    [Fact]
    public void AShortTap_OpensTheCard()
    {
        var js = Attached();
        js.Execute("pane.on.pointerdown(ev(link)); pane.on.pointerup(ev(link)); hold(); var a = ev(link); window.listeners.click(a);");

        Assert.False(js.Evaluate("a.prevented").AsBoolean());
        Assert.Equal(string.Empty, Calls(js));
    }

    [Fact]
    public void AHeldCard_WhoseMenuOfAndroidComesAfterOurs_AsksOnce()
    {
        var js = Attached();
        js.Execute("pane.on.pointerdown(ev(link)); hold(); var c = ev(link); pane.on.contextmenu(c);");

        Assert.Equal("OpenMessageMenu|m1|false|10|20", Calls(js));
        Assert.True(js.Evaluate("c.prevented").AsBoolean());
    }

    [Fact]
    public void AScrollThatBeginsOnAMessage_LeavesTheBrowsersMenuOfACard()
    {
        var js = Attached();
        js.Execute("pane.on.pointerdown(ev(message)); pane.on.pointermove(ev(message, { clientY: 60 })); pane.on.pointercancel(ev(message)); var c = ev(link); pane.on.contextmenu(c);");

        Assert.Equal(string.Empty, Calls(js));
        Assert.False(js.Evaluate("c.prevented").AsBoolean());
    }

    [Fact]
    public void TheRightButton_AndEnter_AskWithThePlace_AndTheWidth()
    {
        var js = Attached();
        js.Execute("window.isWide = true; var c = ev(message, { pointerType: 'mouse' }); pane.on.pointerdown(c); hold(); pane.on.contextmenu(c); pane.on.keydown(ev(message, { key: 'Enter' }));");

        Assert.Equal("OpenMessageMenu|m1|true|10|20;OpenMessageMenu|m1|true|100|200", Calls(js));
    }

    [Fact]
    public void OnesOwnMessage_ALink_AndASelectedText_KeepTheBrowsersMenu()
    {
        var js = Attached();
        js.Execute("var a = ev(own), b = ev(link), c = ev(message); pane.on.contextmenu(a); pane.on.contextmenu(b); selected = 'word'; pane.on.contextmenu(c);");

        Assert.Equal(string.Empty, Calls(js));
        Assert.False(js.Evaluate("a.prevented || b.prevented || c.prevented").AsBoolean());
    }

    [Fact]
    public void Detached_ListensToNothing()
    {
        var js = Attached();
        js.Execute("detach('t');");

        Assert.Equal(0, js.Evaluate("Object.keys(pane.on).length").AsNumber());
    }

    [Theory]
    [InlineData("null", "704px", "68px")]
    [InlineData("{ x: 300, y: 400 }", "300px", "400px")]
    [InlineData("{ x: 990, y: 790 }", "712px", "692px")]
    public void TheMenu_HangsUnderItsKey_OrStandsAtThePoint_AndNeverLeavesTheScreen(string point, string left, string top)
    {
        var js = Attached();
        js.Execute("var panel = new El(); panel.offsetWidth = 280; panel.offsetHeight = 100; openMenu('t', panel, root, " + point + ", dotnet);");

        Assert.Equal(left, js.Evaluate("panel.style.left").AsString());
        Assert.Equal(top, js.Evaluate("panel.style.top").AsString());
    }

    [Fact]
    public void TheOpenMenu_IsWalkedByArrows_ClosedByEscapeAndAPressOutside_AndGivesTheFocusBack()
    {
        var js = Attached();
        js.Execute("""
            var opener = new El(), first = new El(), second = new El(), panel = new El();
            panel.inside = [first, second]; panel.offsetWidth = 280; panel.offsetHeight = 100;
            opener.focus(); openMenu('t', panel, root, null, dotnet);
            var atOpen = document.activeElement === first;
            window.listeners.keydown(ev(first, { key: 'ArrowDown' }));
            var atSecond = document.activeElement === second;
            document.listeners.pointerdown(ev(first));
            var silent = dotnet.calls.length;
            document.listeners.pointerdown(ev(own));
            window.listeners.keydown(ev(second, { key: 'Escape' }));
            closeMenu('t');
            """);

        Assert.True(js.Evaluate("atOpen && atSecond").AsBoolean());
        Assert.Equal(0, js.Evaluate("silent").AsNumber());
        Assert.Equal("CloseMenu;CloseMenu", Calls(js));
        Assert.True(js.Evaluate("document.activeElement === opener && !window.listeners.keydown && !document.listeners.pointerdown").AsBoolean());
    }

    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/chat-menu.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir.FullName, relative));
    }
}
