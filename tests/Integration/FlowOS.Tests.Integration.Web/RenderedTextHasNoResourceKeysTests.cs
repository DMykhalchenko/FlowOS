// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7821 (E0-T, D44 §7a) — no resource key reaches what a visitor sees on the public site, WITH DATA behind it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LocalizerKeysExistGuardTests"/> reads the code: it catches <c>Localizer["Key"]</c> with no resx entry. It cannot see
/// a key built at runtime, a key read through reflection, or one that leaks into the markup around the localizer (#7759).
/// <see cref="PublicRoutesRawKeyTests"/> renders every public route, but a route with a parameter is requested with a
/// placeholder and answers its «not found» state — the data states are never drawn. This test draws them: it boots the real
/// host on a migrated database, seeds the demo studio and the mock studio, and renders what the sitemap advertises, the
/// router's routes, the seeded studios' own links and a missing page — in both cultures — through
/// <see cref="RawResourceKeyScanner"/>'s three detectors.
/// </para>
/// <para>
/// The scanner's third detector, the domain-code shape (<c>schedule.slot_already_started</c>), is here because the Pascal shape
/// cannot see a key spelled in lowercase with underscores — which is exactly what leaked in #7759; the owner kept it on 2026-10-16.
/// </para>
/// <para>
/// One fact on purpose: the boot (all migrations, then the seeds) is the cost, and xUnit builds the class again per fact. The
/// scanner's own controls — it must say «yes» before its «no» means anything — need no container and live in
/// <see cref="RawResourceKeyScannerTests"/>. Admin routes are out of scope (they need a sign-in and a tenant): the next step is
/// the same detectors on <c>/admin/*</c> under a test user.
/// </para>
/// </remarks>
[Trait("Category", "RequiresContainer")]
[Collection(MockupsSeedCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class RenderedTextHasNoResourceKeysTests(ITestOutputHelper output) : IAsyncLifetime
{
    private static readonly string[] Cultures = ["uk", "en"];

    // What the seeds put on the public site (checked on the scenarios, 2026-10-16). They are NAMED here, as well as read from
    // the sitemap: a seed that stops serving one of them is then a visible skip, not a quietly smaller sweep.
    private static readonly string[] SeededRoutes =
    [
        "/", "/practitioners", "/privacy", "/offer", "/refund-policy", "/contacts", "/account/sign-in",
        "/s/demo-studio", "/s/demo-studio/classes", "/s/demo-studio/shop",
        "/pages/demo-studio/about", "/pages/demo-studio/pricing", "/pages/demo-studio/faq",
        "/s/mock-prostir", "/s/mock-prostir/classes", "/s/mock-prostir/shop", "/s/mock-prostir-empty",
    ];

    private static readonly Regex Gate = new("/[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}", RegexOptions.Compiled);

    private static readonly Regex InternalLink = new("""href="(?<path>/(?:s|p|pages)/[^"#?]*)""", RegexOptions.Compiled);

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_rendered_keys_" + Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, string?> _savedEnvironment = [];

    private RenderedKeysWebFactory _factory = default!;
    private string _connectionString = string.Empty;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);

        SetEnvironment("FLOWOS_APPLY_MIGRATIONS", "true");
        // The seed uploads photos; the default media root is /var/flowos, which a test host cannot write.
        SetEnvironment("Media__Filesystem__RootPath", Path.Combine(Path.GetTempPath(), "flowos-rendered-keys-media", Guid.NewGuid().ToString("N")));
        SetEnvironment("ConnectionStrings__Platform", _connectionString);
        SetEnvironment("ConnectionStrings__Integrations", _connectionString);

        _factory = new RenderedKeysWebFactory(_connectionString);
        // Building the host is what migrates. The scenarios are run by the test itself: SeedRunner swallows a failing
        // scenario's exception, and a swallowed failure here would read as «the site has no data».
        _ = _factory.Services;
    }

    public async Task DisposeAsync()
    {
        _factory.Dispose();
        foreach (var (name, value) in _savedEnvironment)
            Environment.SetEnvironmentVariable(name, value);
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task NoPublicRoute_WithTheSeedServed_RendersAResourceKey_InEitherCulture()
    {
        var catalog = ResourceKeyCatalog.LoadFromRepository();
        Assert.True(catalog.Count > 1000, $"the catalog read {catalog.Count} key names — the *.resx files were not found, and the exact detector is blind");

        await SeedAsync(new ContentHubShowcaseScenario());
        await SeedAsync(new MockupsScenario());

        using var client = _factory.CreateClient(new() { AllowAutoRedirect = false });
        var clock = Stopwatch.StartNew();

        var routes = await RoutesAsync(client);
        var found = new List<string>();
        var unexpected = new List<string>();
        var skipped = new SortedSet<string>(StringComparer.Ordinal);
        var rendered = 0;
        var seenStudioName = false;

        foreach (var culture in Cultures)
        {
            using var cultureClient = _factory.CreateClient(new() { AllowAutoRedirect = false });
            cultureClient.DefaultRequestHeaders.Add("Cookie", PublicRouteSource.CultureCookie(culture));

            foreach (var (route, origin) in routes)
            {
                var response = await cultureClient.GetAsync(route);
                var status = (int)response.StatusCode;
                var shown = route;

                if (status is >= 300 and < 400)
                {
                    var location = response.Headers.Location?.ToString() ?? "?";

                    // A missing page answers with a redirect to the «not found» page: that page is what a visitor reads, so it
                    // is followed, once, and its words are scanned.
                    if (origin == "missing page" && response.Headers.Location is { } next && !next.IsAbsoluteUri)
                    {
                        response.Dispose();
                        response = await cultureClient.GetAsync(next);
                        status = (int)response.StatusCode;
                        shown = $"{route} → {location}";
                    }
                    else if (PublicRouteSource.KnownRedirects.Contains(route))
                    {
                        skipped.Add($"{route} — a named redirect ({status}), no body");
                        continue;
                    }
                    else if (origin == "link")
                    {
                        // A link a public page offers that leads an anonymous visitor to a gate (buy, book): a state of the page.
                        skipped.Add($"{Gate.Replace(route, "/{id}")} (link) — {status} to {location}: a gate for an anonymous visitor");
                        continue;
                    }
                    else
                    {
                        unexpected.Add($"[{culture}] {route} ({origin}) → {status} to {location} (redirects an anonymous visitor)");
                        continue;
                    }
                }

                if (status >= 500)
                {
                    unexpected.Add($"[{culture}] {shown} ({origin}) → {status}");
                    continue;
                }

                var html = await response.Content.ReadAsStringAsync();
                response.Dispose();

                // A seeded or advertised route that is «not found» was not drawn WITH DATA: say so, scan its words anyway. The
                // router's own placeholder routes (/s/x-test) are «not found» by construction, and the placeholder sweep owns them.
                if (status == 404 && origin is "seeded" or "sitemap" or "link")
                    skipped.Add($"{route} ({origin}) — 404: the seed did not serve it, its «not found» words are scanned instead");

                rendered++;
                if (route == "/s/demo-studio" && status == 200 && html.Contains("Demo Studio", StringComparison.Ordinal))
                    seenStudioName = true;

                foreach (var finding in RawResourceKeyScanner.Scan(html, catalog))
                    found.Add($"[{culture}] {shown} ({status}): {finding}");
            }
        }

        clock.Stop();
        output.WriteLine($"{routes.Count} routes × {Cultures.Length} cultures = {routes.Count * Cultures.Length}: {rendered} read, "
            + $"{routes.Count * Cultures.Length - rendered} not. {clock.Elapsed.TotalSeconds:F1}s in all, "
            + $"{clock.Elapsed.TotalMilliseconds / Math.Max(rendered, 1):F0} ms per page (after the boot and the seed).");
        output.WriteLine("Routes by origin: " + string.Join(", ", routes.GroupBy(r => r.Value).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
        foreach (var line in skipped)
            output.WriteLine("skipped (both cultures): " + line);

        // The sweep's own controls: a run that read nothing, or read only «not found» pages, would satisfy «no key found» for
        // the wrong reason. The studio's own name on its own page proves the seed reached the page.
        Assert.True(unexpected.Count == 0, "These public routes did not render a page:\n" + string.Join('\n', unexpected));
        Assert.True(rendered > routes.Count, $"only {rendered} pages were read of {routes.Count * Cultures.Length} requested");
        Assert.True(seenStudioName, "/s/demo-studio did not render «Demo Studio» — the seed did not reach the page, so the data states were not drawn");

        Assert.True(found.Count == 0,
            $"{found.Count} resource key(s) reached a public page (the localizer had no entry and fell back to the key). Add the key to the\n"
            + "resx pair — or, if the word is real text, to RawResourceKeyScanner.Allowed with the reason — or, for a live leak this test\n"
            + "just found, file a bug and add a temporary entry that links it:\n" + string.Join('\n', found));
    }

    // route → where it came from, so a skip or a failure says which source asked for the route.
    private async Task<SortedDictionary<string, string>> RoutesAsync(HttpClient client)
    {
        var routes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Add(string route, string origin) => routes.TryAdd(route, origin);

        foreach (var route in PublicRouteSource.Routes()) Add(route, "router");
        foreach (var route in SeededRoutes) Add(route, "seeded");
        Add($"/no-such-page-{Guid.NewGuid():N}", "missing page");

        // What the host itself advertises as public: the studios, their classes and shops, their pages, the practitioners.
        using (var sitemap = await client.GetAsync("/sitemap.xml"))
        {
            Assert.True(sitemap.IsSuccessStatusCode, $"/sitemap.xml answered {(int)sitemap.StatusCode} — the routes with data cannot be listed");
            var document = XDocument.Parse(await sitemap.Content.ReadAsStringAsync());
            foreach (var loc in document.Descendants().Where(e => e.Name.LocalName == "loc"))
                if (Uri.TryCreate(loc.Value, UriKind.Absolute, out var uri))
                    Add(uri.AbsolutePath, "sitemap");
        }

        // One hop along the links a studio's or a practitioner's own page offers (its tabs): «все вкладки, которые рендерятся по ссылке».
        foreach (var start in routes.Keys.Where(r => r.StartsWith("/s/", StringComparison.Ordinal) || r.StartsWith("/p/", StringComparison.Ordinal)).ToList())
        {
            using var page = await client.GetAsync(start);
            if (!page.IsSuccessStatusCode) continue;
            foreach (Match link in InternalLink.Matches(await page.Content.ReadAsStringAsync()))
                Add(link.Groups["path"].Value.TrimEnd('/'), "link");
        }

        return routes;
    }

    private async Task SeedAsync(ISeedScenario scenario)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scenario.SeedAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private void SetEnvironment(string name, string value)
    {
        _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }
}

internal sealed class RenderedKeysWebFactory(string connectionString) : FlowOSWebFactory(connectionString)
{
    protected override IDictionary<string, string?> AdditionalConfiguration() =>
        new Dictionary<string, string?> { ["Seo:BaseUrl"] = "https://rendered-keys.test" };

    protected override void ConfigureContexts(IServiceCollection services) => RepointEveryRegisteredContext(services);
}
