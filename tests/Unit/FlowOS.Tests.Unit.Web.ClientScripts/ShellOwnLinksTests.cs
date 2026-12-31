// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #13905, #13988 — the app's rules for links to a new tab and to a part of the open page, executed as the SHIPPED JavaScript against a minimal DOM stub.
///
/// What this covers: WHICH links lose their target. What it cannot: that the web view then routes them — that is the live check.
public sealed class ShellOwnLinksTests
{
    private const string Stub = """
        var listeners = [], captured = true, shown = null, prevented = false;
        var location = { origin: 'https://0.0.0.1', pathname: '/p/olena', search: '' };
        var document = { addEventListener: function (t, fn, capture) { if (t === 'click') { listeners.push(fn); captured = captured && capture; } },
            getElementById: function (id) { return id === 'pub-about' ? { scrollIntoView: function () { shown = id; } } : null; } };
        function listener(e) { listeners.forEach(function (fn) { fn(e); }); }
        function link(origin) { return { origin: origin, target: '_blank', removeAttribute: function (n) { if (n === 'target') this.target = ''; } }; }
        function press(a) { listener({ target: { closest: function (s) { return s === 'a[target]' ? a : null; } } }); }
        """;

    [Theory]
    [InlineData("https://0.0.0.1", "")]
    [InlineData("https://t.me", "_blank")]
    public void OnlyALinkOfThePagesOwnOrigin_LosesItsNewTab(string origin, string target)
    {
        var js = Load();
        js.Execute($"var a = link('{origin}'); press(a);");

        Assert.Equal(target, js.Evaluate("a.target").AsString());
        Assert.True(js.Evaluate("captured").AsBoolean());
    }

    // #13988 — a section key of a teacher's page: «back» must leave the page, not walk the sections.
    [Theory]
    [InlineData("/p/olena", "", "#pub-about", true)]
    [InlineData("/p/olena", "", "#nothing", false)]
    [InlineData("/p/olena", "?tab=about", "#pub-about", false)]
    [InlineData("/p/daria", "", "#pub-about", false)]
    public void ALinkToAPartOfTheOpenPage_MovesThePage_AndIsNoStep(string path, string search, string hash, bool here)
    {
        var js = Load();
        js.Execute($"var a = {{ origin: location.origin, pathname: '{path}', search: '{search}', hash: '{hash}' }};"
            + "listener({ target: { closest: function (s) { return s === 'a[target]' ? null : a; } }, preventDefault: function () { prevented = true; } });");

        Assert.Equal(here, js.Evaluate("prevented").AsBoolean());
        Assert.Equal(here ? "pub-about" : null, js.Evaluate("shown").ToObject() as string);
    }

    [Fact]
    public void AClickOnNoLink_AndOnWhatIsNotAnElement_IsLeftAlone()
    {
        var js = Load();

        Assert.Null(Record.Exception(() => js.Execute("press(null); listener({ target: {} });")));
    }

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub);
        engine.Execute(File.ReadAllText(Path.Combine(Root(), "src", "App", "FlowOS.App", "wwwroot", "js", "own-links.js")));
        return engine;
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
