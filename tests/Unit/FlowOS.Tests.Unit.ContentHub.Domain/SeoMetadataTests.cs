using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

// #4845 — a filled field always wins over anything derived; a blank one falls back to the page,
// not to nothing.
public class SeoMetadataTests
{
    [Fact]
    public void Effective_UsesStoredFields_WhenAllAreSet()
    {
        var seo = new SeoMetadata("Meta Title", "Meta description.", "https://cdn.example/photo.jpg");

        var effective = seo.Effective("Page Title", "Rich text body.", "p.abc.def");

        Assert.Equal("Meta Title", effective.Title);
        Assert.Equal("Meta description.", effective.Description);
        Assert.Equal("https://cdn.example/photo.jpg", effective.OgImageUrl);
        Assert.Null(effective.OgImageMediaRef);
    }

    [Fact]
    public void Effective_TitleFallsBackToPageTitle_WhenMetaTitleBlank()
    {
        var seo = new SeoMetadata(null, null, null);

        var effective = seo.Effective("Page Title", null, null);

        Assert.Equal("Page Title", effective.Title);
    }

    [Fact]
    public void Effective_DescriptionFallsBackToPageTitle_WhenNoTextBlockExists()
    {
        var seo = new SeoMetadata(null, null, null);

        var effective = seo.Effective("Page Title", null, null);

        Assert.Equal("Page Title", effective.Description);
    }

    [Fact]
    public void Effective_DescriptionDerivesFromFirstRichTextBlock_NotFromTitle()
    {
        var seo = new SeoMetadata(null, null, null);

        var effective = seo.Effective("Page Title", "A calm space for practice.", null);

        Assert.Equal("A calm space for practice.", effective.Description);
        Assert.NotEqual("Page Title", effective.Description);
    }

    [Theory]
    [InlineData("## A calm space", "A calm space")]
    [InlineData("**Bold** and _italic_ and `code`.", "Bold and italic and code.")]
    [InlineData("[Learn more](https://example.com) about us.", "Learn more about us.")]
    [InlineData("![alt](https://example.com/x.png) A caption.", "A caption.")]
    [InlineData("- one\n- two\n- three", "one two three")]
    [InlineData("> a quote", "a quote")]
    [InlineData("> - a quoted list item", "a quoted list item")]
    public void Effective_DescriptionExcerpt_StripsMarkdownSyntax(string markdown, string expected)
    {
        var seo = new SeoMetadata(null, null, null);

        var effective = seo.Effective("Page Title", markdown, null);

        Assert.Equal(expected, effective.Description);
    }

    // A lone underscore/asterisk not paired with a matching marker is ordinary text, not emphasis —
    // stripping it would mangle handles, emails and snake_case identifiers in the public meta tag.
    [Fact]
    public void Effective_DescriptionExcerpt_PreservesUnderscores_InOrdinaryWords()
    {
        var seo = new SeoMetadata(null, null, null);

        var effective = seo.Effective(
            "Page Title", "Follow us at studio_yoga_odesa or email info_contact@example.com", null);

        Assert.Equal("Follow us at studio_yoga_odesa or email info_contact@example.com", effective.Description);
    }

    // A surrogate pair (e.g. an emoji) must never be split by the truncation cut.
    [Fact]
    public void Effective_DescriptionExcerpt_DoesNotSplitASurrogatePair_AtTheTruncationBoundary()
    {
        var seo = new SeoMetadata(null, null, null);
        var padding = new string('a', SeoMetadata.DescriptionExcerptMaxLength - 1);
        var markdown = padding + "😀 more text after the emoji to force truncation well past it.";

        var effective = seo.Effective("Page Title", markdown, null);

        Assert.DoesNotContain(effective.Description, c => char.IsSurrogate(c));
    }

    [Fact]
    public void Effective_DescriptionExcerpt_TruncatesAtWordBoundary_WithEllipsis()
    {
        var seo = new SeoMetadata(null, null, null);
        var longText = string.Join(' ', Enumerable.Repeat("word", 40));

        var effective = seo.Effective("Page Title", longText, null);

        Assert.True(effective.Description.Length <= SeoMetadata.DescriptionExcerptMaxLength + 1);
        Assert.EndsWith("…", effective.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("  ", effective.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Effective_OgImage_UsesExplicitUrl_OverBlockImage()
    {
        var seo = new SeoMetadata(null, null, "https://cdn.example/explicit.jpg");

        var effective = seo.Effective("Page Title", null, "p.abc.def");

        Assert.Equal("https://cdn.example/explicit.jpg", effective.OgImageUrl);
        Assert.Null(effective.OgImageMediaRef);
    }

    [Fact]
    public void Effective_OgImage_FallsBackToFirstImageBlock_WhenNoExplicitUrl()
    {
        var seo = new SeoMetadata(null, null, null);

        var effective = seo.Effective("Page Title", null, "p.abc.def");

        Assert.Null(effective.OgImageUrl);
        Assert.Equal("p.abc.def", effective.OgImageMediaRef);
    }

    [Fact]
    public void Effective_OgImage_IsNullBoth_WhenNeitherExplicitNorBlockImageExist()
    {
        var seo = new SeoMetadata(null, null, null);

        var effective = seo.Effective("Page Title", null, null);

        Assert.Null(effective.OgImageUrl);
        Assert.Null(effective.OgImageMediaRef);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_NormalizesBlankFields_ToNull(string blank)
    {
        var seo = SeoMetadata.Create(blank, blank, blank);

        Assert.Null(seo.MetaTitle);
        Assert.Null(seo.MetaDescription);
        Assert.Null(seo.OgImageUrl);
    }

    [Fact]
    public void Create_TrimsSurroundingWhitespace_OnNonBlankFields()
    {
        var seo = SeoMetadata.Create("  Title  ", "  Description  ", "  https://cdn.example/photo.jpg  ");

        Assert.Equal("Title", seo.MetaTitle);
        Assert.Equal("Description", seo.MetaDescription);
        Assert.Equal("https://cdn.example/photo.jpg", seo.OgImageUrl);
    }
}
