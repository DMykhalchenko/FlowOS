// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

// #7543 (DEC-299 / D33): what the static offline page and the install script may say and do. The page is a file with no request pipeline, so only a text guard can hold it.
public sealed class OfflinePageAndInstallPromiseGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    [Fact]
    public void OfflinePage_PromisesNeitherACacheNorWallet_SaysNothingIsLost_AndRunsNoInlineScript()
    {
        var page = Read("src/Web/FlowOS.Web/wwwroot/offline.html");
        var script = Read("src/Web/FlowOS.Web/wwwroot/js/offline.js");

        // No promise of a cache («completed offline», «saved offline», «available offline») and nothing about Wallet (#7232), in either language and in either file.
        foreach (var banned in new[] { "кеш", "кэш", "cache", "Wallet", "Гаманець", "завантажувалась офлайн", "available offline", "saved offline" })
        {
            Assert.DoesNotContain(banned, page, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(banned, script, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Немає інтернету", page);
        Assert.Contains("записи й оплати не втрачено", page);
        Assert.Contains("Your bookings and payments are not lost", script);

        // The app's CSP is `script-src 'self'`: an inline <script> or an `on…=` handler in this static page is refused by the browser and silently never runs
        // (the English switch and the Retry button were exactly that). Behaviour is the external file, and it opens the page by itself on `online`.
        Assert.DoesNotMatch(@"<script(?![^>]*\bsrc=)[^>]*>", page);
        Assert.DoesNotMatch(@"\son[a-z]+\s*=", page);
        Assert.Contains("/js/offline.js", page);

        // The service worker serves this one file for ANY failed navigation, and the document keeps the URL that was requested: after a failed /me/feed a relative
        // `js/offline.js` resolves to /me/js/offline.js, which is neither cached nor served. Every reference is root-relative.
        foreach (System.Text.RegularExpressions.Match reference in System.Text.RegularExpressions.Regex.Matches(page, @"(?:href|src)=""([^""]+)"""))
            Assert.StartsWith("/", reference.Groups[1].Value);
        Assert.Contains("addEventListener('online'", script);
    }

    // The page must work with no network, so its script is in the service worker's precache like theme.js beside it.
    [Fact]
    public void OfflineScript_IsPrecachedByTheServiceWorker()
    {
        Assert.Contains("'/js/offline.js'", Read("src/Web/FlowOS.Web/wwwroot/service-worker.js"));
    }

    // #11319 / ADR-0031: the block «Ваш розклад» is drawn from the snapshot that /js/offline-snapshot.js reads. The page needs that script with no network, so it is a root-relative
    // <script src> BEFORE offline.js (which reads it when it runs) and it is in the worker's precache (an install that lists a missing file fails whole, so it must exist too).
    [Fact]
    public void OfflinePage_LoadsTheSnapshotReader_BeforeItsOwnScript_AndTheWorkerPrecachesIt()
    {
        var page = Read("src/Web/FlowOS.Web/wwwroot/offline.html");

        var reader = page.IndexOf("src=\"/js/offline-snapshot.js\"", StringComparison.Ordinal);
        var own = page.IndexOf("src=\"/js/offline.js\"", StringComparison.Ordinal);
        Assert.True(reader >= 0 && own > reader, "offline.html must load /js/offline-snapshot.js before /js/offline.js");
        Assert.Contains("'/js/offline-snapshot.js'", Read("src/Web/FlowOS.Web/wwwroot/service-worker.js"));
        Assert.True(File.Exists(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/wwwroot/js/offline-snapshot.js")));
    }

    [Fact]
    public void InstallScript_SilencesNotNow_ForThirtyDays_AndNoDismissalIsStoredByTheBanner()
    {
        var script = Read("src/Web/FlowOS.Web/wwwroot/js/install-prompt.js");

        Assert.Contains("DISMISS_FLOOR_MS = 30 * 24 * 60 * 60 * 1000", script);
        Assert.DoesNotContain("14 * 24 * 60 * 60 * 1000", script);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
