using System.Net;
using System.Text.RegularExpressions;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// DEC-412 (owner 2026-11-16, #10476) against the running app, not the pieces: `/en/…` is the application under a path base, so the landing answers in English at
// `/en`, in Ukrainian at `/`, each with its own `lang`, canonical, `<base href>` and the same three hreflang; a page with no English text answers `/en/…` with a 301 to
// the root; the URL decides the language above the cookie. The sitemap carries the same alternates.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class PublicLanguageEndpointTests(ScenarioWorld world)
{
    private const string Origin = "https://lang.test";

    private static async Task<(HttpResponseMessage Response, string Html)> Get(HttpClient client, string path, string? cookie = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (cookie is not null)
            request.Headers.Add("Cookie", cookie);
        var response = await client.SendAsync(request);
        return (response, await response.Content.ReadAsStringAsync());
    }

    private static HttpClient NoRedirects(LanguageWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = new Uri(Origin) });

    private static string Lang(string html) => Regex.Match(html, "<html lang=\"([a-z]+)\"").Groups[1].Value;

    private static string Canonical(string html) => Regex.Match(html, "<link rel=\"canonical\" href=\"([^\"]+)\"").Groups[1].Value;

    private static string BaseHref(string html) => Regex.Match(html, "<base href=\"([^\"]+)\"").Groups[1].Value;

    private static string[] Alternates(string html) =>
        [.. Regex.Matches(html, "<link rel=\"alternate\" hreflang=\"([^\"]+)\" href=\"([^\"]+)\"").Select(m => $"{m.Groups[1].Value} {m.Groups[2].Value}")];

    [Fact]
    public async Task TheLanding_IsUkrainianAtTheRoot_AndEnglishAtSlashEn_EachItsOwnCanonicalWithTheSameAlternates()
    {
        await using var factory = new LanguageWebFactory(world.ConnectionString);
        using var client = NoRedirects(factory);

        var (ukResponse, uk) = await Get(client, "/");
        var (enResponse, en) = await Get(client, "/en");

        Assert.True(ukResponse.StatusCode == HttpStatusCode.OK, $"/ answered {ukResponse.StatusCode} → {ukResponse.Headers.Location}");
        Assert.Equal(HttpStatusCode.OK, enResponse.StatusCode);
        Assert.Equal("uk", Lang(uk));
        Assert.Equal("en", Lang(en));
        Assert.Equal("/", BaseHref(uk));
        Assert.Equal("/en/", BaseHref(en));
        string[] alternates = ["uk https://lang.test/", "en https://lang.test/en", "x-default https://lang.test/"];
        Assert.Equal(alternates, Alternates(uk));
        Assert.Equal(alternates, Alternates(en));
        Assert.EndsWith("/en", Canonical(en));
        Assert.EndsWith("/", Canonical(uk));
        Assert.DoesNotContain("/en", Canonical(uk).Replace("https://lang.test", string.Empty));
    }

    // #10495 — a link inside the English landing is an address under /en for every page that has an English version; the served page, not only the component, links nowhere that answers Ukrainian.
    [Fact]
    public async Task TheEnglishLanding_LinksToTheEnglishVersionOfEveryPageThatHasOne()
    {
        await using var factory = new LanguageWebFactory(world.ConnectionString);
        using var client = NoRedirects(factory);

        var (response, en) = await Get(client, "/en");
        var hrefs = Regex.Matches(en, "<a [^>]*?href=\"(/[^\"]*)\"").Select(m => m.Groups[1].Value.Replace("&amp;", "&")).ToArray();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string[] reached = ["/en/pricing", "/en/privacy", "/en/contacts", "/en#lp-tools"];
        Assert.All(reached, r => Assert.Contains(r, hrefs));
        var leaving = hrefs.Where(h => !h.StartsWith("//", StringComparison.Ordinal) && !PublicLanguage.TryStripEnglishPrefix(h.Split('?', '#')[0], out _) && PublicLanguage.HasEnglish(h.Split('?', '#')[0])).ToArray();
        Assert.True(leaving.Length == 0, "Links that leave the English version: " + string.Join(", ", leaving));
    }

    [Fact]
    public async Task TheUrlDecidesTheLanguage_AboveTheCookie_WithNoRedirectByCookie()
    {
        await using var factory = new LanguageWebFactory(world.ConnectionString);
        using var client = NoRedirects(factory);
        const string english = ".AspNetCore.Culture=c%3Den%7Cuic%3Den";
        const string ukrainian = ".AspNetCore.Culture=c%3Duk%7Cuic%3Duk";

        var (ukWithEnglishCookie, uk) = await Get(client, "/", english);
        var (enWithUkrainianCookie, en) = await Get(client, "/en", ukrainian);

        Assert.Equal(HttpStatusCode.OK, ukWithEnglishCookie.StatusCode);
        Assert.Equal(HttpStatusCode.OK, enWithUkrainianCookie.StatusCode);
        Assert.Equal("uk", Lang(uk));
        Assert.Equal("en", Lang(en));
    }

    [Theory]
    [InlineData("/en/s/syntez", "/s/syntez")]
    [InlineData("/en/p/anna", "/p/anna")]
    [InlineData("/en/guides/yoga-na-podoli", "/guides/yoga-na-podoli")]
    [InlineData("/en/practitioners?x=1", "/practitioners?x=1")]
    public async Task APageWithNoEnglishText_AnswersEnglish301ToTheRoot(string path, string location)
    {
        await using var factory = new LanguageWebFactory(world.ConnectionString);
        using var client = NoRedirects(factory);

        var (response, _) = await Get(client, path);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(location, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ThereIsNoRussianVersion()
    {
        await using var factory = new LanguageWebFactory(world.ConnectionString);
        using var client = NoRedirects(factory);

        var (response, _) = await Get(client, "/ru");

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task TheStaticAssetsAreServedUnderTheEnglishPrefixToo()
    {
        await using var factory = new LanguageWebFactory(world.ConnectionString);
        using var client = NoRedirects(factory);

        var (plain, _) = await Get(client, "/robots.txt");
        var (prefixed, _) = await Get(client, "/en/robots.txt");

        Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
        Assert.Equal(HttpStatusCode.OK, prefixed.StatusCode);
    }
}

internal sealed class LanguageWebFactory(string connectionString) : FlowOSWebFactory(connectionString)
{
    protected override void ConfigureContexts(IServiceCollection services) => RepointEveryRegisteredContext(services);

    // So the assertions do not depend on the TestServer's host name.
    protected override IDictionary<string, string?> AdditionalConfiguration() => new Dictionary<string, string?> { ["Seo:BaseUrl"] = "https://lang.test" };
}
