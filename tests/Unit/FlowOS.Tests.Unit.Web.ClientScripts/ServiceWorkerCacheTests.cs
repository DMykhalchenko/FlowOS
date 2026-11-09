using Jint;
using Xunit;

namespace FlowOS.Tests.Unit.Web.ClientScripts;

/// #6244 — the app-shell worker must not answer a NEW build's asset request from an OLD build's cache.
///
/// After a deploy the page HTML comes from the network and links `css/app.css?v=<new>`, but the worker
/// still controlling that page is the previous build's. Its lookup ignores the query string, so it
/// served the previous `app.css`, and the new markup rendered against old CSS for the life of the
/// document: #6184's picker list reached prod with the browser's default bullets.
///
/// Runs the SHIPPED `wwwroot/service-worker.js` under Jint (same reasoning as CropGeometryTests: a port
/// is a second implementation) with the worker globals stubbed, and records only whether the worker
/// claimed the request with `respondWith` — the cache path — or left it to the network.
///
/// What this canNOT cover: install/activate timing and a real browser's Cache Storage. The two-deploy
/// sequence itself was reproduced in Chromium for #6244 (stale before the fix, fresh after); this file
/// guards the decision that made the difference.
public sealed class ServiceWorkerCacheTests
{
    private const string WorkerVersion = "old";

    [Fact]
    public void ARequestForANewerAssetVersion_GoesToTheNetwork_NotTheOutgoingWorkersCache()
    {
        Assert.False(ClaimsFromCache("/css/app.css?v=new"));
    }

    // The control: the same stylesheet at the worker's OWN version is still served from its cache, so the
    // assertion above fails for the version mismatch and not because the worker stopped caching.
    [Fact]
    public void ARequestForTheWorkersOwnAssetVersion_IsServedFromItsCache()
    {
        Assert.True(ClaimsFromCache($"/css/app.css?v={WorkerVersion}"));
    }

    // offline.html links its shell assets without a version, and those must keep resolving offline.
    [Fact]
    public void AnUnversionedShellAssetRequest_IsServedFromTheCache()
    {
        Assert.True(ClaimsFromCache("/css/app.css"));
    }

    // The install seeds the new worker's cache. A stylesheet or script fetched by its PLAIN path can come from the edge's copy of
    // the previous build (held for hours), and the lookup — which ignores the query — then answers `app.css?v=<new>` with it: the
    // new scoped bundle rendered against an old app.css (the round keys of the public pages lost their style, staging 2026-11-09).
    // So the css/js the pages link are fetched with the worker's own version; the unversioned shell files keep their plain path.
    [Fact]
    public void TheInstall_FetchesTheLinkedCssAndJsByTheirVersionedUrl()
    {
        var installed = InstalledUrls();

        Assert.Contains($"/css/app.css?v={WorkerVersion}", installed);
        Assert.Contains($"/js/app.js?v={WorkerVersion}", installed);
        Assert.DoesNotContain("/css/app.css", installed);
    }

    // The control: the files linked without a version keep their plain path (offline.html looks them up exactly), so the assertion
    // above fails for the rewrite and not because the install fetched nothing.
    [Fact]
    public void TheInstall_KeepsTheUnversionedShellFilesOnTheirPlainPath()
    {
        var installed = InstalledUrls();

        Assert.Contains("/offline.html", installed);
        Assert.Contains("/manifest.webmanifest", installed);
    }

    private static string[] InstalledUrls()
    {
        var js = new Engine();
        js.Execute(WorkerGlobals);
        js.Execute(File.ReadAllText(LocateShippedWorker()));
        js.Execute("""
            var installed = [];
            caches.open = function () { return { then: function (f) { f({ addAll: function (reqs) { reqs.forEach(function (r) { installed.push(r.url); }); } }); return { then: function () {} }; } }; };
            listeners.install({ waitUntil: function () {} });
            """);

        return js.Evaluate("installed.join('|')").AsString().Split('|');
    }

    private static bool ClaimsFromCache(string path)
    {
        var js = new Engine();
        js.Execute(WorkerGlobals);
        js.Execute(File.ReadAllText(LocateShippedWorker()));
        js.Execute($$"""
            var claimed = false;
            listeners.fetch({
                request: { method: 'GET', mode: 'no-cors', url: 'https://flowos.test{{path}}' },
                respondWith: function () { claimed = true; }
            });
            """);

        return js.GetValue("claimed").AsBoolean();
    }

    // Just enough of the ServiceWorkerGlobalScope for the worker to load and handle a fetch. Jint has no
    // WHATWG URL, so a minimal one parses origin, pathname and the query.
    private const string WorkerGlobals = $$"""
        var listeners = {};
        var self = {
            location: {
                origin: 'https://flowos.test',
                toString: function () { return 'https://flowos.test/service-worker.js?v={{WorkerVersion}}'; }
            },
            addEventListener: function (type, handler) { listeners[type] = handler; },
            skipWaiting: function () {},
            clients: { claim: function () { return Promise.resolve(); } }
        };
        function URL(href) {
            var m = /^(https?:\/\/[^\/?#]+)([^?#]*)(\?[^#]*)?/.exec(String(href));
            var query = {};
            (m[3] || '').slice(1).split('&').forEach(function (pair) {
                if (!pair) return;
                var i = pair.indexOf('=');
                query[i < 0 ? pair : pair.slice(0, i)] = i < 0 ? '' : pair.slice(i + 1);
            });
            this.origin = m[1];
            this.pathname = m[2] || '/';
            this.searchParams = {
                get: function (k) { return Object.prototype.hasOwnProperty.call(query, k) ? query[k] : null; }
            };
        }
        var caches = {
            match: function () { return Promise.resolve({}); },
            open: function () { return Promise.resolve({ put: function () {}, addAll: function () {} }); },
            keys: function () { return Promise.resolve([]); }
        };
        function fetch() { return Promise.resolve({ ok: true, clone: function () { return this; } }); }
        function Request(path) { this.url = path; }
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
