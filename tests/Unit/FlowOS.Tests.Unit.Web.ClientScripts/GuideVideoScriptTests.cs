// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #12020 (board GuideVideoStates) — `guide-video.js`, the SHIPPED module, against a minimal DOM stub: the clip plays only while
/// on screen, «less motion» waits for the play key, and video_start / video_complete go out once each with the guide and the clip.
///
/// What this cannot cover: that a real browser fires IntersectionObserver and the media events, and that play() starts the
/// download — that is the live pass on the page.
public sealed class GuideVideoScriptTests
{
    private const string Stub = """
        var tracked = [];
        var reduced = false;
        var window = { flowosAnalytics: { track: function (n, p) { tracked.push(n + ':' + p.guide + ':' + p.clip); } },
                       matchMedia: function () { return { matches: reduced }; } };
        var observers = [];
        function IntersectionObserver(cb) { this.cb = cb; observers.push(this); }
        IntersectionObserver.prototype.observe = function () { };
        IntersectionObserver.prototype.disconnect = function () { this.gone = true; };
        function Node() { this.listeners = {}; }
        Node.prototype.addEventListener = function (t, fn) { this.listeners[t] = fn; };
        Node.prototype.removeEventListener = function (t) { delete this.listeners[t]; };
        Node.prototype.fire = function (t) { if (this.listeners[t]) this.listeners[t]({}); };
        var video = new Node();
        video.paused = true; video.muted = false; video.currentTime = 0; video.duration = 10; video.plays = 0;
        video.play = function () { this.paused = false; this.plays++; return { catch: function () { } }; };
        video.pause = function () { this.paused = true; };
        var key = new Node();
        key.hidden = true;
        var figure = { querySelector: function (s) { return s === 'video' ? video : key; } };
        function see(ratio) { observers[0].cb([{ isIntersecting: ratio > 0, intersectionRatio: ratio }]); }
        function at(t) { video.currentTime = t; video.fire('timeupdate'); }
        """;

    private static Engine Load(bool reduced)
    {
        var engine = new Engine();
        engine.Execute(Stub + ReadShipped().Replace("export function", "function"));
        engine.Execute($"reduced = {(reduced ? "true" : "false")}; attach(figure, 'yoga-na-podoli', 'g1-guest-books');");
        return engine;
    }

    private static bool Paused(Engine js) => js.Evaluate("video.paused").AsBoolean();

    [Fact]
    public void TheClip_Plays_OnlyWhileHalfOfItIsOnScreen()
    {
        var js = Load(reduced: false);

        Assert.True(Paused(js));
        Assert.True(js.Evaluate("key.hidden").AsBoolean());
        js.Execute("see(0.3)");
        Assert.True(Paused(js));
        js.Execute("see(0.8)");
        Assert.False(Paused(js));
        js.Execute("see(0)");
        Assert.True(Paused(js));
    }

    // Blazor sets `muted` as an attribute only; without the property Chrome refuses play() with no gesture (measured live, #12020).
    [Fact]
    public void Attach_MutesTheClip_ByTheProperty() =>
        Assert.True(Load(reduced: false).Evaluate("video.muted").AsBoolean());

    [Fact]
    public void UnderLessMotion_ThePosterStays_UntilThePlayKeyIsPressed()
    {
        var js = Load(reduced: true);

        Assert.False(js.Evaluate("key.hidden").AsBoolean());
        js.Execute("see(1)");
        Assert.True(Paused(js));
        js.Execute("key.fire('click')");
        Assert.False(Paused(js));
        Assert.True(js.Evaluate("key.hidden").AsBoolean());
        js.Execute("see(0)");
        Assert.True(Paused(js));
    }

    [Fact]
    public void StartAndComplete_AreSentOnceEach_WithTheGuideAndTheClip()
    {
        var js = Load(reduced: false);

        js.Execute("see(1); video.fire('playing'); at(3); at(9.9); at(0.1); video.fire('playing'); at(9.9); at(0.2)");

        Assert.Equal("video_start:yoga-na-podoli:g1-guest-books,video_complete:yoga-na-podoli:g1-guest-books", js.Evaluate("tracked.join(',')").AsString());
    }

    [Fact]
    public void Complete_IsNotSent_BeforeTheEnd()
    {
        var js = Load(reduced: false);

        js.Execute("see(1); video.fire('playing'); at(2); at(5); at(8)");

        Assert.Equal("video_start:yoga-na-podoli:g1-guest-books", js.Evaluate("tracked.join(',')").AsString());
    }

    [Fact]
    public void Detach_StopsTheObserverAndTheClip()
    {
        var js = Load(reduced: false);

        js.Execute("see(1); detach(figure)");

        Assert.True(Paused(js));
        Assert.True(js.Evaluate("observers[0].gone === true").AsBoolean());
    }

    private static string ReadShipped()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/js/guide-video.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);

            dir = dir.Parent;
        }

        throw new FileNotFoundException(relative);
    }
}
