// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #8968 (D52-S3, D52-L2) — what a keyboard gets from the public booking sheets, executed as the SHIPPED JavaScript against a minimal DOM stub:
/// the page beneath is inert below 64rem and live from it, Esc is the scrim's own click, and Tab stays inside the sheet.
///
/// What this covers: the three rules. What it cannot: that a real browser applies `inert` to a subtree and honours `focus({ preventScroll })`
/// — that is the live keyboard pass at 390 px.
public sealed class PublicBookingSheetKeyboardTests
{
    private const string Stub = """
        var listeners = { document: [], window: [] };
        function Node2(name) { this.name = name; this.attrs = {}; this.children = []; this.parentElement = null; this.stops = []; this.clicks = 0; this.tagName = 'DIV'; }
        Node2.prototype.setAttribute = function (k, v) { this.attrs[k] = v; };
        Node2.prototype.removeAttribute = function (k) { delete this.attrs[k]; };
        Node2.prototype.hasAttribute = function (k) { return k in this.attrs; };
        Node2.prototype.getClientRects = function () { return [1]; };
        Node2.prototype.focus = function () { document.activeElement = this; };
        Node2.prototype.click = function () { this.clicks++; };
        Node2.prototype.contains = function (n) { for (var x = n; x; x = x.parentElement) { if (x === this) return true; } return false; };
        Node2.prototype.querySelector = function (sel) { return sel.indexOf('scrim') >= 0 ? this.scrim || null : (this.sheet || null); };
        Node2.prototype.querySelectorAll = function () { return this.stops; };
        function add(parent, child) { child.parentElement = parent; parent.children.push(child); return child; }

        var body = new Node2('body');
        var beneath = add(body, new Node2('beneath'));
        var page = add(body, new Node2('page'));
        var scrim = add(page, new Node2('scrim'));
        var sheet = add(page, new Node2('sheet'));
        var first = add(sheet, new Node2('first')), last = add(sheet, new Node2('last'));
        sheet.stops = [first, last];
        page.scrim = scrim; page.sheet = sheet;

        var documentElement = new Node2('html');
        var document = {
            activeElement: body, body: body, documentElement: documentElement, readyState: 'complete',
            querySelector: function (sel) { return sel.indexOf('sheet-page') >= 0 ? page : null; },
            querySelectorAll: function () { return []; },
            addEventListener: function (t, fn) { listeners.document.push({ t: t, fn: fn }); }
        };
        var window = {
            innerWidth: 390, sessionStorage: { getItem: function () { return null; }, setItem: function () { }, removeItem: function () { } },
            history: { back: function () { } }, location: { origin: 'https://x', pathname: '/' },
            addEventListener: function (t, fn) { listeners.window.push({ t: t, fn: fn }); },
            getComputedStyle: function () { return { fontSize: '16px', visibility: 'visible' }; }
        };
        function key(k, shift) {
            var e = { key: k, shiftKey: !!shift, defaultPrevented: false, prevented: 0, preventDefault: function () { this.prevented++; this.defaultPrevented = true; } };
            listeners.document.filter(function (l) { return l.t === 'keydown'; }).forEach(function (l) { l.fn(e); });
            return e;
        }
        """;

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub + ReadShipped());
        return engine;
    }

    private static bool Inert(Engine e, bool open, int width) =>
        e.Evaluate($"window.FlowOSBookingSheet.beneathIsInert({(open ? "true" : "false")}, {width}, 16)").AsBoolean();

    [Theory]
    [InlineData(390, true)]
    [InlineData(1023, true)]
    [InlineData(1024, false)]
    [InlineData(1440, false)]
    public void ThePageBeneath_IsInertBelow64rem_AndLiveFromIt(int width, bool inert)
        => Assert.Equal(inert, Inert(Load(), open: true, width));

    [Fact]
    public void WithNoSheetOpen_NothingIsInert()
        => Assert.False(Inert(Load(), open: false, 390));

    [Fact]
    public void OnAPhone_TheSiblingsOfTheSheetGoInert_AndTheSheetDoesNot()
    {
        var e = Load();

        Assert.False(e.Evaluate("'inert' in page.attrs").AsBoolean());
        Assert.True(e.Evaluate("'inert' in beneath.attrs").AsBoolean());
    }

    [Fact]
    public void FromDesktopWidth_ThePageBeneathStaysLive()
    {
        var e = new Engine();
        e.Execute(Stub.Replace("innerWidth: 390", "innerWidth: 1440") + ReadShipped());

        Assert.False(e.Evaluate("'inert' in beneath.attrs").AsBoolean());
    }

    [Fact]
    public void Escape_IsTheScrimsOwnClick()
    {
        var e = Load();

        e.Evaluate("key('Escape')");

        Assert.Equal(1, e.Evaluate("scrim.clicks").AsNumber());
    }

    [Fact]
    public void Escape_PressedInsideADialogOverTheSheet_IsLeftToThatDialog()
    {
        var e = Load();

        e.Execute("var over = { closest: function (s) { return s === '[role=\"dialog\"]' ? this : null; } };");
        e.Execute("listeners.document.filter(function (l) { return l.t === 'keydown'; }).forEach(function (l) { l.fn({ key: 'Escape', target: over, defaultPrevented: false, preventDefault: function () { } }); });");

        Assert.Equal(0, e.Evaluate("scrim.clicks").AsNumber());
    }

    [Fact]
    public void Tab_OnTheLastKey_WrapsToTheFirst_AndShiftTabOnTheFirstToTheLast()
    {
        var e = Load();

        e.Execute("document.activeElement = last;");
        var forward = e.Evaluate("key('Tab', false).prevented").AsNumber();
        Assert.Equal(1, forward);
        Assert.True(e.Evaluate("document.activeElement === first").AsBoolean());

        var back = e.Evaluate("key('Tab', true).prevented").AsNumber();
        Assert.Equal(1, back);
        Assert.True(e.Evaluate("document.activeElement === last").AsBoolean());
    }

    [Fact]
    public void Tab_FromOutsideTheSheet_ComesBackInside()
    {
        var e = Load();

        e.Execute("document.activeElement = beneath;");
        e.Evaluate("key('Tab', false)");

        Assert.True(e.Evaluate("sheet.contains(document.activeElement)").AsBoolean());
    }

    // #13976 — the window «Приватність і реклама» is drawn beside the sheet and lies over it: inert, its switch could not be pressed on a phone.
    [Fact]
    public void ADialogDrawnOverTheSheetFromOutside_StaysLive_AndKeepsItsKeys()
    {
        var e = new Engine();
        e.Execute(Stub + """
            var over = add(body, new Node2('over')); over.attrs['data-over-booking-sheet'] = '';
            var inside = add(over, new Node2('inside'));
            document.activeElement = inside;
            document.querySelector = function (sel) { return sel.indexOf('sheet-page') >= 0 ? page : sel === '[data-over-booking-sheet] [role="dialog"]' ? inside : null; };
            """ + ReadShipped());

        Assert.False(e.Evaluate("'inert' in over.attrs").AsBoolean());
        Assert.True(e.Evaluate("'inert' in beneath.attrs").AsBoolean());
        Assert.True(e.Evaluate("document.activeElement === inside").AsBoolean());
        Assert.Equal(0, e.Evaluate("key('Tab', false).prevented").AsNumber());
        e.Evaluate("key('Escape')");
        Assert.Equal(0, e.Evaluate("scrim.clicks").AsNumber());
    }

    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/public-booking-sheet.js";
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
