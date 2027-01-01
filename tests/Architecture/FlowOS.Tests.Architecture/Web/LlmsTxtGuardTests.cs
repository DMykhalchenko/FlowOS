// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.Web.Help;
using FlowOS.Web.SEO;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #9978 — <c>/llms.txt</c> is generated from the sitemap's sources, and these two rules keep it that way
/// (visibility baseline §6.2): it never links a person or a space, and every URL it lists is one the
/// sitemap advertises. A page that is not in the sitemap is not a page the owner meant an agent to read.
/// </summary>
public sealed class LlmsTxtGuardTests
{
    private const string Base = "https://flowos.example";

    private static readonly HelpArticle[] Articles =
    [
        new("how-to-book", "Як записатися", "Як записатися на заняття онлайн.", HelpRole.Learning, "Учень", "/help/how-to-book", 2, new DateOnly(2026, 11, 1), [],
            [new HelpStep(1, "Відкрити", "Відкрийте сторінку заняття.\nНатисніть «Записатися».", "main", null)], "intro"),
    ];

    private static string[] Urls(string body) =>
        Regex.Matches(body, @"\]\((?<u>[^)]+)\)").Select(m => m.Groups["u"].Value).ToArray();

    [Fact]
    public void TheBody_LinksNoPersonAndNoSpace()
    {
        var urls = Urls(LlmsTxtBuilder.Build(Base, Articles));

        Assert.NotEmpty(urls);
        Assert.DoesNotContain(urls, u => u.Contains("/p/", StringComparison.Ordinal) || u.Contains("/s/", StringComparison.Ordinal));
    }

    [Fact]
    public void EveryUrl_IsAlsoInTheSitemap()
    {
        var advertised = SitemapPolicy.AdvertisedStaticRoutes.ToHashSet(StringComparer.Ordinal);
        var urls = Urls(LlmsTxtBuilder.Build(Base, Articles));

        Assert.NotEmpty(urls);
        foreach (var url in urls)
        {
            Assert.StartsWith(Base, url, StringComparison.Ordinal);
            var path = url[Base.Length..];
            path = path.Length == 0 ? "/" : path;
            Assert.True(
                advertised.Contains(path) || path.StartsWith("/help/", StringComparison.Ordinal),
                $"{path} is in llms.txt but not advertised by the sitemap.");
        }
    }

    [Fact]
    public void AnArticle_IsListedWithItsDescription()
    {
        Assert.Contains($"]({Base}/help/how-to-book): Як записатися на заняття онлайн.\n", LlmsTxtBuilder.Build(Base, Articles), StringComparison.Ordinal);
    }

    // The control for the two rules above: they must be able to say no. A route the sitemap does not
    // advertise is dropped from the body even though the builder knows its title.
    [Fact]
    public void ARouteTheSitemapDoesNotAdvertise_IsNotListed()
    {
        var urls = Urls(LlmsTxtBuilder.Build(Base, Articles));

        Assert.DoesNotContain($"{Base}/discover", urls);
        Assert.Contains($"{Base}/practitioners", urls);
        Assert.Contains($"{Base}/help/how-to-book", urls);
    }
}
