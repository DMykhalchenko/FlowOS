// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #13905 — the app's rule for links to a new tab, executed as the SHIPPED JavaScript against a minimal DOM stub.
///
/// What this covers: WHICH links lose their target. What it cannot: that the web view then routes them — that is the live check.
public sealed class ShellOwnLinksTests
{
    private const string Stub = """
        var listener = null, captured = null;
        var location = { origin: 'https://0.0.0.1' };
        var document = { addEventListener: function (t, fn, capture) { if (t === 'click') { listener = fn; captured = capture; } } };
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
