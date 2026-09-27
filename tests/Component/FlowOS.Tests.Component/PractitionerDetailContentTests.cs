// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #6316 — before this, the sheet was hero-only: a practitioner with a bio, social links, teaching
// studios, a gallery or a public profile slug showed none of it, and a practitioner with many
// upcoming classes had every one of them rendered, unbounded. Canon:
// docs/ui/components/PractitionerDetail/spec.md → "Content below the hero" / "Upcoming classes —
// bounded".
public sealed class PractitionerDetailContentTests : FlowOSTestContext
{
    private static PractitionerClassDto Class(int hoursFromNow) => new(
        Guid.NewGuid(), $"Клас {hoursFromNow}",
        DateTimeOffset.UtcNow.AddHours(hoursFromNow), DateTimeOffset.UtcNow.AddHours(hoursFromNow + 1),
        "Студія", 10, 2);

    private static PractitionerFeedItemDto Row(
        string? bio = null,
        IReadOnlyList<SocialLinkDto>? socialLinks = null,
        IReadOnlyList<string>? galleryRefs = null,
        string? defaultGalleryRef = null,
        string slug = "",
        IReadOnlyList<PractitionerStudioDto>? studios = null,
        IReadOnlyList<PractitionerClassDto>? classes = null) => new(
            Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: ["Hatha"], Element: "Wood",
            City: "Київ", Classes: classes ?? [], ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
            SubLine: classes is { Count: > 0 } ? null : "Поки без занять",
            Bio: bio, SocialLinks: socialLinks, GalleryRefs: galleryRefs, DefaultGalleryRef: defaultGalleryRef,
            Slug: slug, Studios: studios);

    [Fact]
    public void Bio_Present_Renders()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(bio: "Практикую 10 років.")));

        Assert.Equal("Практикую 10 років.", cut.Find(".prd-bio").TextContent);
    }

    [Fact]
    public void Bio_Absent_NoBioElement()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(bio: null)));

        Assert.Empty(cut.FindAll(".prd-bio"));
    }

    [Fact]
    public void SocialLinks_Present_RenderAsLinksToTheirUrls()
    {
        IReadOnlyList<SocialLinkDto> links = [new SocialLinkDto("Instagram", "https://instagram.com/olena")];
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(socialLinks: links)));

        var social = cut.Find(".prd-social");
        Assert.Equal("https://instagram.com/olena", social.GetAttribute("href"));
    }

    [Fact]
    public void SocialLinks_Absent_NoSocialsSection()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(socialLinks: null)));

        Assert.Empty(cut.FindAll(".prd-socials"));
    }

    [Fact]
    public void Studios_Present_RenderChipsLinkingToStudioSlug()
    {
        IReadOnlyList<PractitionerStudioDto> studios = [new PractitionerStudioDto(Guid.NewGuid(), "Синтез", "syntez")];
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(studios: studios)));

        var chip = cut.Find(".prd-studio");
        Assert.Equal("/s/syntez", chip.GetAttribute("href"));
        Assert.Contains("Синтез", cut.Find(".prd-studio-title").TextContent);
    }

    [Fact]
    public void Studio_WithLogo_ChipCarriesTheStudiosOwnLogo()
    {
        IReadOnlyList<PractitionerStudioDto> studios = [new PractitionerStudioDto(Guid.NewGuid(), "Синтез", "syntez", "logo-key")];
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(studios: studios)));

        var logo = cut.Find(".prd-studio .prd-studio-logo");
        Assert.Contains("/media/logo-key", logo.InnerHtml);
    }

    [Fact]
    public void Studio_WithoutLogo_ChipFallsBackToTheInitial()
    {
        IReadOnlyList<PractitionerStudioDto> studios = [new PractitionerStudioDto(Guid.NewGuid(), "Синтез", "syntez")];
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(studios: studios)));

        var logo = cut.Find(".prd-studio .prd-studio-logo");
        Assert.DoesNotContain("/media/", logo.InnerHtml);
        Assert.Contains("С", logo.TextContent);
    }

    [Fact]
    public void Studios_Absent_NoStudiosSection()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(studios: null)));

        Assert.Empty(cut.FindAll(".prd-studios"));
    }

    [Fact]
    public void Gallery_Present_RendersGallerySection()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(galleryRefs: ["g1", "g2"])));

        Assert.NotEmpty(cut.FindAll(".prd-gallery"));
    }

    [Fact]
    public void Gallery_Absent_NoGallerySection()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(galleryRefs: [])));

        Assert.Empty(cut.FindAll(".prd-gallery"));
    }

    [Fact]
    public void Slug_Present_RendersLinkToPublicProfile()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(slug: "olena-teacher")));

        var link = cut.Find(".prd-hero .prd-profile-link");
        Assert.Equal("/p/olena-teacher", link.GetAttribute("href"));
    }

    // #6420 REVERSES #6337's icon-only ruling — the link now carries its own visible words rather
    // than relying on an aria-label/title over a bare glyph.
    [Fact]
    public void ProfileLink_IsAVisibleTextLink_NotIconOnly()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(slug: "olena-teacher")));

        var link = cut.Find(".prd-profile-link");
        Assert.False(string.IsNullOrWhiteSpace(link.TextContent.Trim()));
    }

    [Fact]
    public void Slug_Absent_NoProfileLink()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(slug: "")));

        Assert.Empty(cut.FindAll(".prd-profile-link"));
    }

    [Fact]
    public void OneUpcomingClass_RendersOneRow_NoShowMoreControl()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(classes: [Class(1)])));

        Assert.Single(cut.FindAll(".prd-row"));
        Assert.Empty(cut.FindAll(".prd-classes-more"));
    }

    [Fact]
    public void MultipleUpcomingClasses_RendersOnlyTheNearestOne_PlusShowMoreWithRemainingCount()
    {
        var classes = new[] { Class(1), Class(2), Class(3) };
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(classes: classes)));

        Assert.Single(cut.FindAll(".prd-row"));
        Assert.Equal("Клас 1", cut.Find(".prd-row-title").TextContent);
        var more = cut.Find(".prd-classes-more");
        Assert.Contains("2", more.TextContent);
    }

    [Fact]
    public void ShowMoreClasses_Clicked_RevealsTheRestAndRemovesTheControl()
    {
        var classes = new[] { Class(1), Class(2), Class(3) };
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(classes: classes)));

        cut.Find(".prd-classes-more").Click();

        Assert.Equal(3, cut.FindAll(".prd-row").Count);
        Assert.Empty(cut.FindAll(".prd-classes-more"));
    }
}
