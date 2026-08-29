using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #4680 — a page composed before #4593 shipped is skipped by ApplyTenantPagesAsync's slug guard on
// every boot since, so its literal `tel:` CTA never upgraded to the fact form the tenant pages now
// define. This top-up patches ONLY that shape — a shape INV-CONTENT-004 now forbids outright, so it
// can never be an owner's current, intentional edit — and leaves everything else alone.
public class ReferenceSyntezLegacyTelephoneCtaTopUpTests
{
    private static ContentPageDto PageWith(params ContentBlockDto[] blocks) => new(
        Id: Guid.NewGuid(), Slug: "pershyi-vizyt", Title: "Перший візит", Blocks: blocks,
        MetaTitle: null, MetaDescription: null, OgImageUrl: null, Status: "Published",
        PublishedAt: DateTimeOffset.UtcNow, CreatedAt: DateTimeOffset.UtcNow, UpdatedAt: DateTimeOffset.UtcNow);

    private static ContentBlockDto RichText(int order, string markdown) => new(
        Id: Guid.NewGuid(), Order: order, BlockType: "RichText", HeadingText: null, HeadingLevel: null,
        Markdown: markdown, CtaLabel: null, CtaUrl: null, CtaTenantFact: null, EmbedUrl: null,
        EmbedCaption: null, ImageMediaRef: null, ImageAltText: null, ImageCaption: null, GalleryItems: null);

    private static ContentBlockDto LiteralTelCta(int order, string label, string tel) => new(
        Id: Guid.NewGuid(), Order: order, BlockType: "Cta", HeadingText: null, HeadingLevel: null,
        Markdown: null, CtaLabel: label, CtaUrl: tel, CtaTenantFact: null, EmbedUrl: null,
        EmbedCaption: null, ImageMediaRef: null, ImageAltText: null, ImageCaption: null, GalleryItems: null);

    private static ContentBlockDto FactCta(int order, string label, TenantFact fact) => new(
        Id: Guid.NewGuid(), Order: order, BlockType: "Cta", HeadingText: null, HeadingLevel: null,
        Markdown: null, CtaLabel: label, CtaUrl: null, CtaTenantFact: fact, EmbedUrl: null,
        EmbedCaption: null, ImageMediaRef: null, ImageAltText: null, ImageCaption: null, GalleryItems: null);

    private static ContentBlockDto LiteralCta(int order, string label, string url) => new(
        Id: Guid.NewGuid(), Order: order, BlockType: "Cta", HeadingText: null, HeadingLevel: null,
        Markdown: null, CtaLabel: label, CtaUrl: url, CtaTenantFact: null, EmbedUrl: null,
        EmbedCaption: null, ImageMediaRef: null, ImageAltText: null, ImageCaption: null, GalleryItems: null);

    [Fact]
    public void TopUp_APageWithALiteralTelCta_PatchesOnlyThatBlockToTheFactForm()
    {
        var page = PageWith(
            RichText(1, "Оплата на місці."),
            LiteralTelCta(2, "Зателефонувати", "tel:+380633401101"),
            LiteralCta(3, "Написати в Instagram", "https://www.instagram.com/syntez.yoga"));

        var blocks = SyntezStudioFacts.LegacyTelephoneCtaTopUpFor(page);

        Assert.NotNull(blocks);
        Assert.Equal(3, blocks!.Count);
        var patched = Assert.Single(blocks, b => b.BlockType == "Cta" && b.Order == 2);
        Assert.Equal("Зателефонувати", patched.CtaLabel);
        Assert.Null(patched.CtaUrl);
        Assert.Equal(TenantFact.Telephone, patched.CtaTenantFact);
    }

    [Fact]
    public void TopUp_PreservesEveryOtherBlockUntouched_IncludingTheOwnersOwnEdits()
    {
        var ownerEditedProse = "Текст, який власниця дописала сама.";
        var page = PageWith(
            RichText(1, ownerEditedProse),
            LiteralTelCta(2, "Зателефонувати", "tel:+380633401101"),
            LiteralCta(3, "Написати в Instagram", "https://www.instagram.com/syntez.yoga"));

        var blocks = SyntezStudioFacts.LegacyTelephoneCtaTopUpFor(page);

        Assert.NotNull(blocks);
        var richText = Assert.Single(blocks!, b => b.BlockType == "RichText");
        Assert.Equal(ownerEditedProse, richText.Markdown);
        var instagram = Assert.Single(blocks!, b => b.BlockType == "Cta" && b.Order == 3);
        Assert.Equal("https://www.instagram.com/syntez.yoga", instagram.CtaUrl);
        Assert.Null(instagram.CtaTenantFact);
    }

    [Fact]
    public void TopUp_APageAlreadyOnTheFactForm_WritesNothing()
    {
        var page = PageWith(
            RichText(1, "Оплата на місці."),
            FactCta(2, "Зателефонувати", TenantFact.Telephone));

        Assert.Null(SyntezStudioFacts.LegacyTelephoneCtaTopUpFor(page));
    }

    [Fact]
    public void TopUp_APageWithNoCtaAtAll_WritesNothing()
    {
        var page = PageWith(RichText(1, "Оплата на місці."));

        Assert.Null(SyntezStudioFacts.LegacyTelephoneCtaTopUpFor(page));
    }

    // A literal that is NOT a tel: scheme (e.g. the schedule-link CTA on other pages) is left alone —
    // INV-CONTENT-004 only forbids tel:, so this shape can still be an owner's intentional choice.
    [Fact]
    public void TopUp_ANonTelephoneLiteralCta_IsLeftAlone()
    {
        var page = PageWith(FactCta(1, "Placeholder", TenantFact.ScheduleUrl) with { CtaTenantFact = null, CtaUrl = "/s/syntez/classes" });

        Assert.Null(SyntezStudioFacts.LegacyTelephoneCtaTopUpFor(page));
    }
}
