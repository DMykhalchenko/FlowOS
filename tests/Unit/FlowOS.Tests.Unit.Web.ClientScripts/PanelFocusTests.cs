// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #7613 — the master-detail panel's focus (D41-F4), executed as the SHIPPED JavaScript against a minimal DOM stub.
///
/// What this covers: WHERE the focus goes when the panel opens and where it comes back to when it closes. What it
/// cannot: that a real browser honours `focus({ preventScroll })` — that is the live keyboard pass.
public sealed class PanelFocusTests
{
    private const string Stub = """
        var document = { activeElement: null, body: { name: 'body' }, h1: null };
        document.querySelector = function () { return document.h1; };
        function El(name) {
            this.name = name; this.attrs = {}; this.isConnected = true; this.heading = null;
            this.nextElementSibling = null; this.previousElementSibling = null; this.parentElement = null;
            this.master = null; this.focusable = true;
        }
        El.prototype.focus = function () { document.activeElement = this; };
        El.prototype.hasAttribute = function (a) { return a in this.attrs; };
        El.prototype.setAttribute = function (a, v) { this.attrs[a] = v; };
        El.prototype.querySelector = function () { return this.heading; };
        El.prototype.closest = function () { return this.master; };
        El.prototype.matches = function () { return this.focusable; };
        El.prototype.contains = function (node) { return node === this || (this.heading !== null && node === this.heading) || (this.inside || []).indexOf(node) >= 0; };

        var row = new El('row');
        var other = new El('other');
        var title = new El('title');
        var panel = new El('panel');
        panel.heading = title;
        document.activeElement = row;
        """;

    [Fact]
    public void Open_FocusesTheFirstHeadingOfThePanel()
    {
        var js = Load();
        js.Execute("open('a', panel);");

        Assert.Equal("title", Active(js));
        Assert.Equal("-1", js.Evaluate("title.attrs.tabindex").AsString());
    }

    [Fact]
    public void Open_WithoutAHeading_FocusesThePanelItself()
    {
        var js = Load();
        js.Execute("panel.heading = null; open('a', panel);");

        Assert.Equal("panel", Active(js));
        Assert.Equal("-1", js.Evaluate("panel.attrs.tabindex").AsString());
    }

    [Fact]
    public void Open_WithNoPanel_DoesNothing()
    {
        var js = Load();
        js.Execute("open('a', null);");

        Assert.Equal("row", Active(js));
    }

    [Fact]
    public void Close_ReturnsTheFocusToTheRowThatOpenedThePanel()
    {
        var js = Load();
        js.Execute("open('a', panel); close('a');");

        Assert.Equal("row", Active(js));
    }

    [Fact]
    public void Close_DoesNotRefocusARowThatLeftThePage()
    {
        var js = Load();
        js.Execute("open('a', panel); row.isConnected = false; close('a');");

        // The positive half is Close_ReturnsTheFocusToTheRowThatOpenedThePanel: the same setup, connected, DOES move it.
        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void Close_ForATokenThatWasNeverOpened_DoesNothing()
    {
        var js = Load();
        js.Execute("other.focus(); close('never');");

        Assert.Equal("other", Active(js));
    }

    [Fact]
    public void Close_ForgetsTheOpener_SoASecondCloseDoesNothing()
    {
        var js = Load();
        js.Execute("open('a', panel); close('a'); other.focus(); close('a');");

        Assert.Equal("other", Active(js));
    }

    [Fact]
    public void TwoPanels_KeepTheirOwnOpeners()
    {
        var js = Load();
        js.Execute("var panel2 = new El('panel2'); open('a', panel); other.focus(); open('b', panel2); close('b'); ");

        // 'b' was opened from `other`, so closing it returns there, not to `row`.
        Assert.Equal("other", Active(js));

        js.Execute("close('a');");
        Assert.Equal("row", Active(js));
    }

    // D41-F6a (3): the action took the row out of the list, so the focus goes to the next row, else the previous one, else
    // the heading of the list, else the page h1 — and each step is skipped when its target is gone too.
    private const string RowsAround = """
        var before = new El('before'), after = new El('after');
        row.previousElementSibling = before; row.nextElementSibling = after;
        """;

    [Fact]
    public void Close_WhenTheRowIsGone_FocusesTheNextRow()
    {
        var js = Load();
        js.Execute(RowsAround + "open('a', panel); row.isConnected = false; close('a');");

        Assert.Equal("after", Active(js));
    }

    [Fact]
    public void Close_WhenTheRowAndTheNextRowAreGone_FocusesThePreviousRow()
    {
        var js = Load();
        js.Execute(RowsAround + "open('a', panel); row.isConnected = false; after.isConnected = false; close('a');");

        Assert.Equal("before", Active(js));
    }

    [Fact]
    public void Close_WhenNoRowIsLeft_FocusesTheHeadingOfTheList()
    {
        var js = Load();
        js.Execute("""
            var master = new El('master'), listTitle = new El('listTitle');
            master.heading = listTitle; row.master = master;
            open('a', panel); row.isConnected = false; close('a');
            """);

        Assert.Equal("listTitle", Active(js));
        Assert.Equal("-1", js.Evaluate("listTitle.attrs.tabindex").AsString());
    }

    [Fact]
    public void Close_WhenThereIsNoListHeading_FocusesThePageH1()
    {
        var js = Load();
        js.Execute("var h1 = new El('h1'); document.h1 = h1; open('a', panel); row.isConnected = false; close('a');");

        Assert.Equal("h1", Active(js));
    }

    [Fact]
    public void Close_ASiblingThatIsNotFocusable_IsSkippedForTheNextOne()
    {
        var js = Load();
        js.Execute(RowsAround + "after.focusable = false; open('a', panel); row.isConnected = false; close('a');");

        // `after` holds nothing the keyboard can reach and has no focusable child (the stub's querySelector gives null).
        Assert.Equal("before", Active(js));
    }

    // #11240 — a dismissal that stepped back inside the open panel took the focused control out of the page; the focus is in the body, and the panel's own Esc never hears the next key.
    [Fact]
    public void KeepInside_PutsTheFocusBackOnThePanelsTitle_WhenItFellToTheBody()
    {
        var js = Load();
        js.Execute("open('a', panel); row.isConnected = false; document.activeElement = document.body; keepInside(panel);");

        Assert.Equal("title", Active(js));
    }

    [Fact]
    public void KeepInside_LeavesAFocusThatIsStillInsideThePanel()
    {
        var js = Load();
        js.Execute("var key = new El('key'); panel.inside = [key]; open('a', panel); document.activeElement = key; keepInside(panel);");

        Assert.Equal("key", Active(js));
    }

    [Fact]
    public void KeepInside_WithNoPanel_DoesNothing()
    {
        var js = Load();
        js.Execute("document.activeElement = document.body; keepInside(null);");

        Assert.Equal("body", Active(js));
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
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/panel-focus.js";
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
