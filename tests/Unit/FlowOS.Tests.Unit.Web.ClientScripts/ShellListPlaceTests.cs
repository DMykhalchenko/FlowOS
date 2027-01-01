// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #13973 — the place of a list under a sheet of the app, executed as the SHIPPED JavaScript against a minimal DOM stub.
///
/// What this covers: WHAT is kept and given back. What it cannot: that the web view folds the list — that is the live check.
public sealed class ShellListPlaceTests
{
    private const string Stub = """
        var window = this;
        var main = { scrollTop: 0 }, band = null, overflow = 'hidden';
        var document = { querySelector: function (s) { return s === '.sh-main' ? main : band; } };
        function getComputedStyle() { return { overflowY: overflow }; }
        function fold() { main.scrollTop = 0; band = { scrollTop: 0 }; }
        """;

    [Fact]
    public void TheList_StandsWhereItWas_UnderTheSheetAndAfterIt()
    {
        var js = Load();
        js.Execute("main.scrollTop = 2308; flowosListPlace.keep(); fold(); flowosListPlace.show();");
        Assert.Equal(2308, js.Evaluate("band.scrollTop").AsNumber());

        js.Execute("band = null; flowosListPlace.giveBack();");
        Assert.Equal(2308, js.Evaluate("main.scrollTop").AsNumber());

        // Given back once: a later call must not move a list the person has scrolled since.
        js.Execute("main.scrollTop = 5; flowosListPlace.giveBack();");
        Assert.Equal(5, js.Evaluate("main.scrollTop").AsNumber());
    }

    [Fact]
    public void ASheetBesideTheList_MovesNothing()
    {
        var js = Load();
        js.Execute("main.scrollTop = 700; flowosListPlace.keep(); band = { scrollTop: 3 }; overflow = 'auto'; flowosListPlace.show();");

        Assert.Equal(3, js.Evaluate("band.scrollTop").AsNumber());
    }

    [Fact]
    public void WithNoPageAndNoSheet_NothingIsThrown()
    {
        var js = Load();

        Assert.Null(Record.Exception(() => js.Execute("main = null; flowosListPlace.keep(); flowosListPlace.show(); flowosListPlace.giveBack();")));
    }

    // #14041 — «‹ Довідка» steps over the articles read on the way, also when the form of a report was opened from one of them and left again.
    [Theory]
    [InlineData("/me/feed /help /help/a", -1)]
    [InlineData("/me/feed /help?q=1 /help/a /help/b", -2)]
    [InlineData("/me/feed /help/a", 0)]
    [InlineData("/help /me/feed /help/a", 0)]
    [InlineData("/helpless /help/a", 0)]
    [InlineData("/help/a", 0)]
    public void TheListBehindAPage_IsFoundOverItsOwnPagesOnly(string steps, int back)
    {
        var js = Load();
        js.Execute($$"""
            var urls = '{{steps}}'.split(' ').map(function (p) { return { url: 'https://0.0.0.1' + p }; });
            var here = { index: urls.length - 1 };
            urls.push({ url: 'https://0.0.0.1/me/feedback' });
            window.navigation = { currentEntry: here, entries: function () { return urls; } };
            """);

        Assert.Equal(back, js.Evaluate("flowosListPlace.stepsTo('/help')").AsNumber());
    }

    [Fact]
    public void AWebViewThatDoesNotTellItsHistory_HasNoListBehind() => Assert.Equal(0, Load().Evaluate("flowosListPlace.stepsTo('/help')").AsNumber());

    // A page drawn at once is shown from its top, whatever place the page before it was left at.
    [Fact]
    public void Top_ShowsThePageFromItsBeginning()
    {
        var js = Load();
        js.Execute("main.scrollTop = 900; flowosListPlace.top();");

        Assert.Equal(0, js.Evaluate("main.scrollTop").AsNumber());
    }

    private static Engine Load()
    {
        var engine = new Engine();
        engine.Execute(Stub);
        engine.Execute(File.ReadAllText(Path.Combine(Root(), "src", "App", "FlowOS.App", "wwwroot", "js", "list-place.js")));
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
