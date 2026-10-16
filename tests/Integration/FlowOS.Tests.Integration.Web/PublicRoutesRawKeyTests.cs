using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7784 (queue row 12, #7754) — every page an anonymous visitor can open is rendered through the REAL host, in both cultures,
/// and its readable text must hold no raw resource key. #7755 guards a key the CODE names and no resx holds; this guards what
/// actually reaches the page, including a key built at runtime or read from a resource the other guard does not know.
/// </summary>
/// <remarks>
/// The routes are READ from the router (every <c>@page</c> component marked <c>[AllowAnonymous]</c>), not listed by hand, so a new
/// public route is covered without anyone remembering it. A route with a parameter is requested with a placeholder, which lands
/// on that page's «not found» state: <b>that is what is rendered, not the page with data</b> — the data states of
/// <c>/s/{slug}</c>, <c>/p/{slug}</c> and the like are not covered here, and the test says how many routes it reached.
/// The scanner's own controls (it must say «yes» to a key) are in <see cref="RawResourceKeyScannerTests"/>.
/// </remarks>
[Trait("Category", "RequiresContainer")]
public sealed class PublicRoutesRawKeyTests(ScenarioWorld world, Xunit.Abstractions.ITestOutputHelper output) : IClassFixture<ScenarioWorld>
{
    private static readonly string[] Cultures = ["uk", "en"];

    [Fact]
    public async Task NoPublicRoute_RendersARawResourceKey_InEitherCulture()
    {
        var routes = PublicRoutes();
        Assert.True(routes.Count > 10, $"expected the public routes, the router gave {routes.Count} — the enumeration reached nothing");

        using var factory = new PublicRoutesWebFactory(world.ConnectionString);
        var found = new List<string>();
        var unexpected = new List<string>();
        var rendered = 0;

        foreach (var culture in Cultures)
        {
            using var client = factory.CreateClient(new() { AllowAutoRedirect = false });
            client.DefaultRequestHeaders.Add("Cookie", $".AspNetCore.Culture=c%3D{culture}%7Cuic%3D{culture}");

            foreach (var route in routes)
            {
                var response = await client.GetAsync(route);
                var status = (int)response.StatusCode;

                // A redirect has no body to read. Two public routes do redirect an anonymous visitor (a state of the page), and
                // they are named; any OTHER redirect is a public route that is not, or is broken — a decision, not a skip.
                if (status is >= 300 and < 400)
                {
                    if (!KnownRedirects.Contains(route))
                        unexpected.Add($"[{culture}] {route} → {status} (redirects an anonymous visitor)");
                    continue;
                }

                // 404 IS a rendered page — the «not found» state of a route requested with a placeholder slug carries its own
                // words, and those are scanned. A 5xx is a broken page: its words say nothing, and it is reported as such.
                if (status >= 500)
                {
                    unexpected.Add($"[{culture}] {route} → {status}");
                    continue;
                }

                rendered++;
                var html = await response.Content.ReadAsStringAsync();
                foreach (var key in RawResourceKeyScanner.Find(html))
                    found.Add($"[{culture}] {route} ({status}): {key}");
            }
        }

        output.WriteLine($"{routes.Count} public routes × {Cultures.Length} cultures: {rendered} read, "
            + $"{routes.Count * Cultures.Length - rendered} not (the named redirects).");

        // The control of the sweep itself: a run that read nothing would satisfy «no key found» for the wrong reason.
        Assert.True(unexpected.Count == 0, "These public routes did not render a page:\n" + string.Join('\n', unexpected));
        Assert.Equal(routes.Count * Cultures.Length - KnownRedirects.Count * Cultures.Length, rendered);

        Assert.True(found.Count == 0,
            "A raw resource key reached a public page (the localizer had no entry and fell back to the key). Add the key to the\n"
            + "resx pair, or — if the word is real text — to RawResourceKeyScanner.Allowed with the reason:\n" + string.Join('\n', found));
    }

    // Public routes that answer an anonymous visitor with a redirect, by design of the page (checked 2026-10-16): the register
    // door sends on to the sign-in sheet, and the Telegram waiting page without a pending sign-in has nothing to wait for.
    private static readonly HashSet<string> KnownRedirects = new(StringComparer.Ordinal)
    {
        "/account/register",
        "/account/telegram-signin/waiting",
    };

    // Every routable component of FlowOS.Web marked [AllowAnonymous], as a concrete path.
    private static IReadOnlyList<string> PublicRoutes()
    {
        var paths = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var type in typeof(Program).Assembly.GetTypes())
        {
            // Every page carries [Authorize] (the shared _Imports), and a public one ALSO says [AllowAnonymous]: that second
            // attribute is what makes a route public, so it is the one read here.
            if (type.IsAbstract || !type.GetCustomAttributes<AllowAnonymousAttribute>(inherit: true).Any())
                continue;

            foreach (var route in type.GetCustomAttributes<RouteAttribute>(inherit: false))
                paths.Add(Concrete(route.Template));
        }

        return paths.ToList();
    }

    // /s/{slug} → /s/test-slug, {id:guid} → a guid, {n:int} → 1, a catch-all {*rest} → x.
    private static string Concrete(string template) =>
        Regex.Replace(template, @"\{\*?(?<name>\w+)(?::(?<constraint>\w+))?\??\}", m => m.Groups["constraint"].Value switch
        {
            "guid" => Guid.Empty.ToString(),
            "int" or "long" => "1",
            "bool" => "true",
            _ => "x-test",
        });
}

internal sealed class PublicRoutesWebFactory(string connectionString) : FlowOSWebFactory(connectionString)
{
    // Every context the host registered is pointed at the one container: a public page may reach any of them, and a context
    // nobody resolves never connects.
    protected override void ConfigureContexts(IServiceCollection services)
    {
        var contexts = services
            .Where(d => d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(DbContextOptions<>))
            .Select(d => d.ServiceType.GetGenericArguments()[0])
            .Distinct()
            .ToList();

        var repoint = typeof(FlowOSWebFactory).GetMethod(nameof(Repoint), BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var context in contexts)
            repoint.MakeGenericMethod(context).Invoke(this, [services]);
    }
}
