// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// <summary>
/// #13556 (D41-V3, D52-K18, D39-G2) — `sheet-follow.js`, the shipped file: a public sheet follows the finger, closes past 60 px or on a
/// throw, goes back when let go short, is raised by its handle when its content overflows, and leaves an in-app browser to close on the move.
/// </summary>
public sealed class PublicSheetFollowScriptTests
{
    private const string Stand = """
        var phone = true, closed = 0, timers = [];
        var window = {
            navigator: { userAgent: 'Mozilla/5.0' },
            matchMedia: function (q) { return { matches: q.indexOf('max-width') >= 0 && phone }; },
            setTimeout: function (f) { timers.push(f); }, requestAnimationFrame: function (f) { timers.push(f); }
        };
        function element() {
            var attrs = {};
            return { style: {}, previousElementSibling: null, offsetHeight: 500, scrollHeight: 500, clientHeight: 500, scrollTop: 0,
                hasAttribute: function (n) { return n in attrs; }, setAttribute: function (n, v) { attrs[n] = v; }, removeAttribute: function (n) { delete attrs[n]; } };
        }
        var sheet = element();
        var onHead = { closest: function () { return {}; } }, onBody = { closest: function () { return null; } };
        function close() { closed++; }
        function isOpen() { return closed === 0; }
        var owner = { close: close, isOpen: isOpen }, other = { close: function () { closed += 100; }, isOpen: function () { return false; } };
        function run() { while (timers.length) timers.shift()(); }
        // A slow drag: the trail's times are equal under the test clock, so the speed is reset to zero before the release.
        var now = 0; Date.now = function () { return now; };
        function drag(target, dy, armed) {
            window.flowosSheetFollow.start(owner, sheet, '.head', target, 0, 0, armed);
            now += 500; var mine = window.flowosSheetFollow.move(owner, 0, dy);
            now += 500; return mine;
        }
        function release(dy) { return window.flowosSheetFollow.end(owner, 0, dy); }
        """;

    [Fact]
    public void ASheetPulledDown_FollowsTheFinger_AndAShortPullGoesBack()
    {
        var e = Load();

        Assert.True(e.Evaluate("drag(onBody, 40, true)").AsBoolean());
        Assert.Equal("translateY(40px)", e.Evaluate("sheet.style.transform").AsString());

        Assert.True(e.Evaluate("release(40)").AsBoolean());
        e.Execute("run()");

        Assert.Equal(0, e.Evaluate("closed").AsNumber());
        Assert.Equal("", e.Evaluate("sheet.style.transform").AsString());
    }

    [Fact]
    public void ATapRightAfterAShortPull_LeavesNoStylesBehind()
    {
        var e = Load();
        e.Execute("drag(onBody, 40, true); release(40); window.flowosSheetFollow.start(owner, sheet, '.head', onBody, 0, 0, true); run(); release(0)");

        Assert.Equal("", e.Evaluate("sheet.style.transform").AsString());
    }

    [Fact]
    public void LetGoPastTheLine_ItCloses_AndDropsItsStyles()
    {
        var e = Load();
        e.Execute("drag(onBody, 90, true); release(90); run()");

        Assert.Equal(1, e.Evaluate("closed").AsNumber());
        Assert.Equal("", e.Evaluate("sheet.style.transform").AsString());
    }

    [Fact]
    public void ADragTheBrowserTookAway_PastTheLine_StillCloses()
    {
        var e = Load();
        e.Execute("drag(onBody, 90, true); window.flowosSheetFollow.cancel(owner); run()");

        Assert.Equal(1, e.Evaluate("closed").AsNumber());
    }

    [Fact]
    public void AnotherScriptsRelease_LeavesTheGestureToItsOwner()
    {
        var e = Load();
        e.Execute("drag(onBody, 90, true)");

        Assert.False(e.Evaluate("window.flowosSheetFollow.end(other, 0, 90)").AsBoolean());
        e.Execute("window.flowosSheetFollow.cancel(other); release(90); run()");

        Assert.Equal(1, e.Evaluate("closed").AsNumber());
    }

    [Fact]
    public void InAnInAppBrowser_AndOnAWideScreen_TheCallerKeepsItsOwnRule()
    {
        var e = Load();
        e.Execute("window.navigator.userAgent = 'Mozilla/5.0 Instagram 300.0'");
        Assert.False(e.Evaluate("drag(onBody, 90, true)").AsBoolean());
        Assert.False(e.Evaluate("release(90)").AsBoolean());
        e.Execute("sheet.scrollHeight = 900; drag(onHead, -60, true); release(-60)");
        Assert.False(e.Evaluate("sheet.hasAttribute('data-full')").AsBoolean());

        e.Execute("window.navigator.userAgent = 'Mozilla/5.0'; phone = false");
        Assert.False(e.Evaluate("drag(onBody, 90, true)").AsBoolean());
        Assert.False(e.Evaluate("release(90)").AsBoolean());
    }

    [Theory]
    [InlineData("onHead", 900, true)]
    [InlineData("onBody", 900, false)]
    [InlineData("onHead", 500, false)]
    public void APullUp_RaisesOnlyFromTheHandle_AndOnlyAnOverflowingSheet(string target, int content, bool raised)
    {
        var e = Load();
        e.Execute($"sheet.scrollHeight = {content}; drag({target}, -60, true); release(-60)");

        Assert.Equal(raised, e.Evaluate("sheet.hasAttribute('data-full')").AsBoolean());
    }

    [Fact]
    public void ARaisedSheet_ComesBackFirst_AndDoesNotClose()
    {
        var e = Load();
        e.Execute("sheet.setAttribute('data-full', ''); drag(onBody, 90, true); release(90); run()");

        Assert.False(e.Evaluate("sheet.hasAttribute('data-full')").AsBoolean());
        Assert.Equal(0, e.Evaluate("closed").AsNumber());
    }

    private static Engine Load()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/sheet-follow.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                var engine = new Engine();
                engine.Execute(Stand);
                engine.Execute(File.ReadAllText(candidate));
                return engine;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"{relative} was not found above {AppContext.BaseDirectory}.");
    }
}
