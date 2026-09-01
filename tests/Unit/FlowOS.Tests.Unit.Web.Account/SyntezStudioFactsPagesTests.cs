// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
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
            SyntezStudioFacts.TenantPages(Facts).Select(p => p.Slug));
    }

    [Fact]
    public void FounderPage_IsActorOwnedAndNotAmongTheTenantPages()
    {
        Assert.Equal("pro-zasnovnytsyu", SyntezStudioFacts.FounderPage(Facts).Slug);
        Assert.DoesNotContain(
            SyntezStudioFacts.FounderPage(Facts).Slug, SyntezStudioFacts.TenantPages(Facts).Select(p => p.Slug));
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

    // #4593 — a CTA's target is either a literal CtaUrl or a CtaTenantFact it addresses, never neither
    // (the empty-value case is a render-time concern, resolved to "no block", not an authoring gap).
    [Fact]
    public void EveryCta_CarriesALabelAndEitherALiteralUrlOrATenantFactAddress()
    {
        foreach (var cta in AllPages().SelectMany(p => p.Blocks).Where(b => b.BlockType == "Cta"))
        {
            Assert.False(string.IsNullOrWhiteSpace(cta.CtaLabel));

            var hasLiteralUrl = !string.IsNullOrWhiteSpace(cta.CtaUrl);
            var hasTenantFact = cta.CtaTenantFact is not null;
            Assert.True(hasLiteralUrl != hasTenantFact, "a CTA must have exactly one of CtaUrl or CtaTenantFact");
        }
    }

    // #4590/#4593 — the studio's published number is its single contact path until booking opens
    // (#3662), so the page that offers "call us" must ADDRESS the tenant fact the settings carry,
    // never store a second copy of it that can silently drift away.
    [Fact]
    public void TheCallCta_AddressesTheStudiosTenantPhoneFact_NotALiteralCopy()
    {
        var telCta = AllPages()
            .SelectMany(p => p.Blocks)
            .Single(b => b.BlockType == "Cta" && b.CtaTenantFact == TenantFact.Telephone);

        Assert.Null(telCta.CtaUrl);
    }

    // Guards the same drift the tel: CTA had, one abstraction later: nothing in TenantPages may hold a
    // literal tel: string — the domain invariant (INV-CONTENT-004) forbids it at write time, but this
    // pins the intent at the source that used to cause it.
    [Fact]
    public void NoInternalContentBlock_HoldsALiteralTelUrl()
    {
        var literalTelUrls = AllPages()
            .SelectMany(p => p.Blocks)
            .Where(b => b.BlockType == "Cta" && b.CtaUrl is not null)
            .Select(b => b.CtaUrl!);

        Assert.All(literalTelUrls, url => Assert.False(url.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)));
    }

    private static IEnumerable<SyntezStudioFacts.PageDefinition> AllPages() =>
        SyntezStudioFacts.TenantPages(Facts).Append(SyntezStudioFacts.FounderPage(Facts));

    // #4871 — synthetic, not the studio's real facts: no real person's name, address, phone, biography
    // or price list belongs in a tracked test file.
    private static readonly ReferenceTenantOptions Facts = new()
    {
        HostName = "Тестова Практикиня",
        StreetAddress = "вул. Тестова, 1",
        Telephone = "+380000000000",
        FounderBio = new ReferenceTenantFounderBioOptions
        {
            Intro = "Тестовий вступний абзац біографії.",
            MedicalEducation = "Тестовий абзац про освіту.",
            ClinicalExperience = "Тестовий абзац про досвід.",
            YogaPath = "Тестовий абзац про практику йоги.",
        },
        Content = new ReferenceTenantContentOptions
        {
            SpaceIntro = "Тестовий опис простору за тестовою адресою.",
            SpaceSubscriptionsNote = "Тестовий опис пробного заняття за тестову ціну.",
            FirstVisitIntro = "Тестовий опис першого візиту за тестову ціну.",
            PriceList = "Тестовий прайс-лист.",
        },
    };
}
