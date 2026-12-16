// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #7613 — the modal sheet's focus management (D41-F3), executed as the SHIPPED JavaScript against a minimal
/// DOM stub.
///
/// What this covers: WHERE the focus goes on open, how Tab wraps, and what happens on close. What it cannot: that
/// a real browser delivers the key events or honours `focus({ preventScroll })` — that is the live keyboard pass.
public sealed class SheetFocusTests
{
    // A sheet with a title and two controls, and an opener outside it. `document.activeElement` is a plain
    // variable that focus() assigns, which is all the module reads.
    private const string Stub = """
        var document = { activeElement: null, body: { name: 'body' }, byId: {}, listeners: {} };
        document.getElementById = function (id) { return document.byId[id] || null; };
        document.addEventListener = function (t, fn) { document.listeners[t] = fn; };
        document.removeEventListener = function (t) { delete document.listeners[t]; };
        function getComputedStyle(n) { return { visibility: n.visibility || 'visible' }; }
        function El(name, inside) {
            this.name = name; this.attrs = {}; this.listeners = {}; this.hidden = false;
            this.isConnected = true; this.rects = 1; this.inside = inside || [];
        }
        El.prototype.focus = function () {
            document.activeElement = this;
            if (document.listeners.focusin) document.listeners.focusin({ target: this });
        };
        El.prototype.hasAttribute = function (a) { return a in this.attrs; };
        El.prototype.setAttribute = function (a, v) { this.attrs[a] = v; };
        El.prototype.addEventListener = function (t, fn) { this.listeners[t] = fn; };
        El.prototype.removeEventListener = function (t) { delete this.listeners[t]; };
        El.prototype.getClientRects = function () { return { length: this.rects }; };
        El.prototype.contains = function (n) { return n === this || this.inside.indexOf(n) >= 0; };
        El.prototype.querySelectorAll = function () { return this.stops; };

        var opener = new El('opener');
        var title = new El('title');
        var first = new El('first');
        var last = new El('last');
        var sheet = new El('sheet', [title, first, last]);
        sheet.stops = [first, last];
        document.byId['t'] = title;
        document.activeElement = opener;

        function press(key, shift) {
            var e = { key: key, shiftKey: !!shift, prevented: false, preventDefault: function () { this.prevented = true; } };
            if (sheet.listeners.keydown) sheet.listeners.keydown(e);
            return e.prevented;
        }
        """;

    [Fact]
    public void Attach_FocusesTheTitle_NotTheDialog()
    {
        var js = Load();
        js.Execute("attach(sheet, 't');");

        Assert.Equal("title", Active(js));
        Assert.Equal("-1", js.Evaluate("title.attrs.tabindex").AsString());
    }

    [Fact]
    public void Attach_WithoutALabelledTitle_FocusesTheDialogItself()
    {
        var js = Load();
        js.Execute("attach(sheet, null);");

        Assert.Equal("sheet", Active(js));
    }

    [Fact]
    public void Attach_IgnoresATitleThatLivesOutsideTheSheet()
    {
        var js = Load();
        js.Execute("var stray = new El('stray'); document.byId['x'] = stray; attach(sheet, 'x');");

        Assert.Equal("sheet", Active(js));
    }

    [Fact]
    public void Tab_FromTheLastControl_WrapsToTheFirst()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); last.focus();");

        Assert.True(js.Evaluate("press('Tab', false)").AsBoolean());
        Assert.Equal("first", Active(js));
    }

    [Fact]
    public void ShiftTab_FromTheTitle_WrapsToTheLast()
    {
        var js = Load();
        js.Execute("attach(sheet, 't');");

        Assert.True(js.Evaluate("press('Tab', true)").AsBoolean());
        Assert.Equal("last", Active(js));
    }

    [Fact]
    public void Tab_InTheMiddleOfTheSheet_IsLeftToTheBrowser()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); first.focus();");

        Assert.False(js.Evaluate("press('Tab', false)").AsBoolean());
        Assert.Equal("first", Active(js));
    }

    [Fact]
    public void AFocusThatArrivesFromOutside_IsPulledBackToWhereItLastWasInside()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); first.focus(); opener.focus();");

        Assert.Equal("first", Active(js));
    }

    [Fact]
    public void AFocusFromOutside_BeforeAnythingInsideWasFocusedByHand_GoesToTheTitle()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); opener.focus();");

        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void WhenTheLastFocusedControlLeftThePage_TheFocusGoesToTheTitle()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); first.focus(); first.isConnected = false; opener.focus();");

        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void AfterDetach_TheFocusMovesFreely()
    {
        var js = Load();
        js.Execute("var other = new El('other'); attach(sheet, 't'); detach(sheet); other.focus();");

        // The positive half is AFocusThatArrivesFromOutside_…: the same move while attached IS reversed.
        Assert.Equal("other", Active(js));
    }

    // #13054 — from 1024px the panel beside a list is not modal; below it the same panel is a sheet like any other.
    private static string Beside(bool wide) =>
        "var window = { matchMedia: function () { return { matches: " + (wide ? "true" : "false") + " }; } };"
        + "sheet.classList = { contains: function (c) { return c === 'fsh-sheet--beside-list'; } };";

    [Fact]
    public void APanelBesideItsList_OnAWideScreen_LetsTheFocusAndTabOut()
    {
        var js = Load();
        js.Execute(Beside(wide: true) + "attach(sheet, 't'); opener.focus();");

        Assert.Equal("opener", Active(js));
        Assert.Equal("false", js.Evaluate("sheet.attrs['aria-modal']").AsString());
        js.Execute("last.focus();");
        Assert.False(js.Evaluate("press('Tab', false)").AsBoolean());
    }

    [Fact]
    public void APanelBesideItsList_OnAPhone_StaysModal()
    {
        var js = Load();
        js.Execute(Beside(wide: false) + "attach(sheet, 't'); opener.focus();");

        Assert.Equal("title", Active(js));
        Assert.True(js.Evaluate("sheet.attrs['aria-modal'] === undefined").AsBoolean());
    }

    [Fact]
    public void OnlyTheTopmostSheetGuardsTheFocus()
    {
        var js = Load();
        js.Execute("""
            var top = new El('top', [new El('topTitle')]); var topTitle = top.inside[0];
            top.stops = []; document.byId['tt'] = topTitle;
            attach(sheet, 't'); attach(top, 'tt');
            """);

        // The upper sheet holds the focus; moving it into the lower one is moving it outside the upper one.
        js.Execute("first.focus();");
        Assert.Equal("topTitle", Active(js));

        // Closing the upper one hands the guard back: now the lower sheet is the one that pulls a stray focus in.
        js.Execute("detach(top); opener.focus();");
        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void AControlThatIsVisibilityHidden_IsSkippedWhenWrapping()
    {
        var js = Load();
        js.Execute("last.visibility = 'hidden'; attach(sheet, 't'); first.focus();");

        // `first` is now the only usable stop, so it is both ends of the loop.
        Assert.True(js.Evaluate("press('Tab', false)").AsBoolean());
        Assert.Equal("first", Active(js));
    }

    [Fact]
    public void AttachingTwice_DoesNotStackTheGuard()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); attach(sheet, 't'); detach(sheet); document.activeElement = null;");

        Assert.False(js.Evaluate("'focusin' in document.listeners").AsBoolean());
    }

    [Fact]
    public void AKeyOtherThanTab_IsNotTouched()
    {
        var js = Load();
        js.Execute("attach(sheet, 't');");

        Assert.False(js.Evaluate("press('Escape', false)").AsBoolean());
        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void Tab_InASheetWithNoControls_KeepsTheFocusOnTheTitle()
    {
        var js = Load();
        js.Execute("sheet.stops = []; attach(sheet, 't');");

        Assert.True(js.Evaluate("press('Tab', false)").AsBoolean());
        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void AControlThatIsNotShown_IsSkippedWhenWrapping()
    {
        var js = Load();
        js.Execute("last.rects = 0; attach(sheet, 't'); first.focus();");

        // `first` is now the only shown stop, so it is both ends of the loop.
        Assert.True(js.Evaluate("press('Tab', false)").AsBoolean());
        Assert.Equal("first", Active(js));
    }

    [Fact]
    public void Detach_ReturnsTheFocusToTheOpener()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); detach(sheet);");

        Assert.Equal("opener", Active(js));
    }

    [Fact]
    public void Detach_DoesNotRefocusAnOpenerThatLeftThePage()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); opener.isConnected = false; detach(sheet);");

        // The positive half is Detach_ReturnsTheFocusToTheOpener: the same setup, connected, DOES move it.
        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void Detach_RemovesTheKeyListener()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); detach(sheet);");

        Assert.False(js.Evaluate("'keydown' in sheet.listeners").AsBoolean());
    }

    [Fact]
    public void AttachingAgain_DoesNotReturnTheFocus_OrStackListeners()
    {
        var js = Load();
        js.Execute("attach(sheet, 't'); first.focus(); attach(sheet, 't');");

        // The second attach re-captures the opener from where the focus is NOW, which is the first control.
        js.Execute("detach(sheet);");
        Assert.Equal("first", Active(js));
    }

    private static string Active(Engine js) => js.Evaluate("document.activeElement.name").AsString();

    private static Engine Load()
    {
        var engine = new Engine();
        // The shipped file is an ES module; Jint runs it as a script, so its two exports are made plain functions.
        engine.Execute(Stub + ReadShipped().Replace("export function", "function"));
        return engine;
    }

    /// Walks up from the test binary to the repo root and reads the file the browser is served — not a copy.
    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/sheet-focus.js";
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
