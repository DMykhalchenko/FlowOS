// SPDX-License-Identifier: Apache-2.0
using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// DEC-336 item 3 (K-C3), #10565 — what the SHIPPED `wwwroot/service-worker.js` hands the browser for a push: at most one
/// button, and the payload's tag as the notification's tag (a newer push of the same subject replaces the older one on the
/// device — the replacement itself is the browser's, this guards that the worker passes the tag through).
///
/// Runs the shipped worker under Jint with the globals stubbed, like ServiceWorkerCacheTests, and records the options the
/// worker passed to `showNotification`. What this canNOT cover: a real browser actually replacing a notification by tag.
public sealed class ServiceWorkerPushTests
{
    [Fact]
    public void APushWithTwoActions_ShowsOnlyTheFirstButton()
    {
        var shown = Push("""{ title: 'T', body: 'B', url: '/x', tag: 'a', actions: [ { action: 'open', title: 'Open' }, { action: 'later', title: 'Later' } ] }""");

        Assert.Equal(1, shown.ActionCount);
        Assert.Equal("Open", shown.FirstActionTitle);
    }

    // The control: one action stays one (with its title), so the assertion above fails for the cap and not because buttons vanished.
    [Fact]
    public void APushWithOneAction_ShowsThatButton()
    {
        var shown = Push("""{ title: 'T', body: 'B', url: '/x', tag: 'a', actions: [ { action: 'open', title: 'Open' } ] }""");

        Assert.Equal(1, shown.ActionCount);
        Assert.Equal("Open", shown.FirstActionTitle);
    }

    [Fact]
    public void APushWithNoActions_ShowsNoButton()
    {
        var shown = Push("""{ title: 'T', body: 'B', url: '/x', tag: 'a' }""");

        Assert.Equal(0, shown.ActionCount);
    }

    [Fact]
    public void TwoPushesOfOneSubject_CarryTheSameTag_AndAnotherSubjectsDoesNot()
    {
        var first = Push("""{ title: 'Place 3', body: 'B', url: '/x', tag: 'subject-1' }""");
        var second = Push("""{ title: 'Place 2', body: 'B', url: '/x', tag: 'subject-1' }""");
        var other = Push("""{ title: 'Other', body: 'B', url: '/y', tag: 'subject-2' }""");

        Assert.Equal("subject-1", first.Tag);
        Assert.Equal(first.Tag, second.Tag);
        Assert.NotEqual(first.Tag, other.Tag);
    }

    private sealed record Shown(int ActionCount, string FirstActionTitle, string Tag);

    private static Shown Push(string payloadLiteral)
    {
        var js = new Engine();
        js.Execute(WorkerGlobals);
        js.Execute(File.ReadAllText(LocateShippedWorker()));
        js.Execute($$"""
            var shownOptions = null;
            self.registration.showNotification = function (title, options) { shownOptions = options; return Promise.resolve(); };
            listeners.push({ data: { json: function () { return ({{payloadLiteral}}); }, text: function () { return ''; } }, waitUntil: function () {} });
            """);

        return new Shown(
            (int)js.Evaluate("shownOptions.actions ? shownOptions.actions.length : 0").AsNumber(),
            js.Evaluate("shownOptions.actions && shownOptions.actions.length ? shownOptions.actions[0].title : ''").AsString(),
            js.Evaluate("shownOptions.tag || ''").AsString());
    }

    // Just enough of the ServiceWorkerGlobalScope for the worker to load and handle a push; the Notification global
    // advertises `actions` the way Chromium does (iOS Safari does not, and the worker then shows none).
    private const string WorkerGlobals = """
        var listeners = {};
        var self = {
            location: { origin: 'https://flowos.test', toString: function () { return 'https://flowos.test/service-worker.js?v=old'; } },
            addEventListener: function (type, handler) { listeners[type] = handler; },
            skipWaiting: function () {},
            clients: { claim: function () { return Promise.resolve(); } },
            registration: { showNotification: function () { return Promise.resolve(); } }
        };
        function Notification() {}
        Notification.prototype.actions = [];
        function URL() { this.searchParams = { get: function () { return null; } }; }
        var caches = {
            match: function () { return Promise.resolve({}); },
            open: function () { return Promise.resolve({ put: function () {}, addAll: function () {} }); },
            keys: function () { return Promise.resolve([]); }
        };
        """;

    private static string LocateShippedWorker()
    {
        const string relative = "src/Web/FlowOS.Web/wwwroot/service-worker.js";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return candidate;

            dir = dir.Parent;
        }

        throw new InvalidOperationException($"could not locate {relative} above {AppContext.BaseDirectory}");
    }
}
