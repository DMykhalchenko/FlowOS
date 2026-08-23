// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Studios;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// The four pages «Синтез» publishes (#4328). These are the studio's live storefront copy, read off staging
// and now the only committed source of it — so what is worth guarding is not the prose but the SHAPE a
// reader never sees until it is wrong on a public page: a block order the renderer walks, and a link.
public class SyntezStudioFactsPagesTests
{
    [Fact]
    public void TenantPages_AreTheThreeStorefrontPages()
    {
        Assert.Equal(
            ["pro-prostir", "pershyi-vizyt", "tsiny"],
            SyntezStudioFacts.TenantPages.Select(p => p.Slug));
    }

    [Fact]
    public void FounderPage_IsActorOwnedAndNotAmongTheTenantPages()
    {
        Assert.Equal("pro-zasnovnytsyu", SyntezStudioFacts.FounderPage.Slug);
        Assert.DoesNotContain(SyntezStudioFacts.FounderPage.Slug, SyntezStudioFacts.TenantPages.Select(p => p.Slug));
    }

    [Fact]
    public void EveryPage_NumbersItsBlocksContiguouslyFromOne()
    {
        foreach (var page in AllPages())
        {
            Assert.Equal(
                Enumerable.Range(1, page.Blocks.Count),
                page.Blocks.Select(b => b.Order));
        }
    }

    [Fact]
    public void EveryPage_OpensWithATitleHeading()
    {
        foreach (var page in AllPages())
        {
            var first = page.Blocks[0];
            Assert.Equal("Heading", first.BlockType);
            Assert.Equal(1, first.HeadingLevel);
        }
    }

    // Staging's own «Ціни» page still links to /s/sintez/classes — the slug retired by #3898, which resolves
    // today only because PublicSurfaceExistenceMiddleware redirects the old name. Copying that link forward
    // would let the retired slug outlive the redirect that hides it, and the page would 404 the day the
    // redirect is removed. A studio's own pages link to the studio at its current address.
    [Fact]
    public void NoInternalLink_PointsAtTheRetiredSlug()
    {
        var internalCtaUrls = AllPages()
            .SelectMany(p => p.Blocks)
            .Where(b => b.BlockType == "Cta")
            .Select(b => b.CtaUrl)
            .Where(url => url is not null && url.StartsWith('/'))
            .ToList();

        Assert.NotEmpty(internalCtaUrls);
        Assert.All(internalCtaUrls, url => Assert.DoesNotContain($"/s/{SyntezStudioFacts.LegacySlug}/", url));
        Assert.All(internalCtaUrls, url => Assert.StartsWith($"/s/{SyntezStudioFacts.Slug}/", url));
    }

    [Fact]
    public void EveryCta_CarriesBothALabelAndATarget()
    {
        foreach (var cta in AllPages().SelectMany(p => p.Blocks).Where(b => b.BlockType == "Cta"))
        {
            Assert.False(string.IsNullOrWhiteSpace(cta.CtaLabel));
            Assert.False(string.IsNullOrWhiteSpace(cta.CtaUrl));
        }
    }

    // The studio's published number is its single contact path until booking opens (#3662), so the page that
    // offers "call us" must offer the number the settings carry — not a second copy that can drift from it.
    [Fact]
    public void TheCallCta_DialsTheStudiosOwnPublishedNumber()
    {
        var telCta = AllPages()
            .SelectMany(p => p.Blocks)
            .Single(b => b.BlockType == "Cta" && b.CtaUrl is not null && b.CtaUrl.StartsWith("tel:", StringComparison.Ordinal));

        Assert.Equal($"tel:{SyntezStudioFacts.Telephone}", telCta.CtaUrl);
    }

    private static IEnumerable<SyntezStudioFacts.PageDefinition> AllPages() =>
        SyntezStudioFacts.TenantPages.Append(SyntezStudioFacts.FounderPage);
}
