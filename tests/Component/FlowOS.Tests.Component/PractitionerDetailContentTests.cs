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

    // #6891 — the practice block is never dropped: a blank bio shows a placeholder so the sheet's divider
    // rhythm does not change with the data.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Bio_Absent_KeepsThePracticeBlock_WithAPlaceholder(string? bio)
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(bio: bio)));

        var block = cut.Find(".prd-bio");
        Assert.Contains("prd-bio-empty", block.ClassName);
        Assert.False(string.IsNullOrWhiteSpace(block.TextContent));
    }

    [Fact]
    public void Bio_Present_IsNotThePlaceholder()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(bio: "Практикую 10 років.")));

        Assert.Empty(cut.FindAll(".prd-bio-empty"));
    }

    // #6891 — «практикує N років» and «N занять» left the hero; the row still carries both numbers.
    [Fact]
    public void Hero_DoesNotStateYearsOfPracticeOrConductedClasses()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row() with
        {
            PracticeSinceYear = DateTimeOffset.UtcNow.Year - 6,
            ConductedClasses = 9,
        }));

        Assert.Single(cut.FindAll(".prd-hero-sub"));
        Assert.Equal("Київ", cut.Find(".prd-hero-sub").TextContent.Trim());
    }

    // #6891 — every block is divided from the next: practice block | keys | studios. A rule is drawn only
    // before a block that exists, so none trails the run and none doubles up.
    [Fact]
    public void Dividers_SeparateKeysAndStudios_FromTheBlockBeforeThem()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner,
            Row(slug: "olena", studios: [new PractitionerStudioDto(Guid.NewGuid(), "Синтез", "syntez")])));

        Assert.Equal(
            ["prd-hero", "prd-bio prd-bio-empty", "prd-divider", "prd-keys-solo", "prd-divider", "prd-studios"],
            cut.Find(".prd-shell").Children.Take(6).Select(e => e.ClassName));
    }

    [Fact]
    public void Dividers_OnlyBeforeBlocksThatExist()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(bio: "Опис.")));

        Assert.Empty(cut.FindAll(".prd-divider"));
    }

    // #6839 — the social keys left this sheet. The row still CARRIES the links (the public pages render them
    // from the same DTO); the sheet must not draw them.
    [Fact]
    public void SocialLinks_Present_AreNotRenderedInTheSheet()
    {
        IReadOnlyList<SocialLinkDto> links = [new SocialLinkDto("Instagram", "https://instagram.com/olena")];
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(socialLinks: links)));

        Assert.Empty(cut.FindAll(".prd-socials"));
        Assert.Empty(cut.FindAll(".prd-social"));
        Assert.Empty(cut.FindAll("a[href='https://instagram.com/olena']"));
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

    // #6839 — the gallery left this sheet too; the row may still carry the refs.
    [Fact]
    public void Gallery_Present_IsNotRenderedInTheSheet()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner,
            Row(galleryRefs: ["g1", "g2"], defaultGalleryRef: "g1")));

        Assert.Empty(cut.FindAll(".prd-gallery"));
        Assert.Empty(cut.FindAll("img[src='/media/g1']"));
    }

    // #6839 — «Переглянути» moved out of the hero into the key group below the bio; without a follow key
    // (no signed-in actor here) it is the lone solo action, never a plate of one.
    [Fact]
    public void Slug_Present_RendersLinkToPublicProfile_InTheKeyGroup_NotTheHero()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(slug: "olena-teacher")));

        var link = Assert.Single(cut.FindAll(".prd-key-link"));
        Assert.Equal("/p/olena-teacher", link.GetAttribute("href"));
        Assert.Empty(cut.FindAll(".prd-hero .prd-key-link"));
        Assert.Empty(cut.FindAll(".prd-keys"));
        Assert.Single(cut.FindAll(".prd-keys-solo .prd-key-link"));
    }

    [Fact]
    public void ProfileLink_IsAVisibleTextKey_NotIconOnly()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(slug: "olena-teacher")));

        Assert.False(string.IsNullOrWhiteSpace(cut.Find(".prd-key-link .prd-key-cap").TextContent.Trim()));
    }

    [Fact]
    public void Slug_Absent_NoProfileKey_AndNoKeyGroup()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(slug: "")));

        Assert.Empty(cut.FindAll(".prd-key-link"));
        Assert.Empty(cut.FindAll(".prd-keys"));
        Assert.Empty(cut.FindAll(".prd-keys-solo"));
    }

    [Fact]
    public void OneUpcomingClass_RendersOneRow_NoShowMoreControl()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(classes: [Class(1)])));

        Assert.Single(cut.FindAll(".prd-row"));
        Assert.Empty(cut.FindAll(".prd-classes-more"));
    }

    // #7218 — the nearest class only: no expander, no further rows, under its own caption.
    [Fact]
    public void MultipleUpcomingClasses_RendersOnlyTheNearestOne_AndNoExpander()
    {
        var classes = new[] { Class(1), Class(2), Class(3) };
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(classes: classes)));

        Assert.Single(cut.FindAll(".prd-row"));
        Assert.Equal("Клас 1", cut.Find(".prd-row-title").TextContent);
        Assert.Empty(cut.FindAll(".prd-classes-more"));
        Assert.Contains("Next class", cut.Find(".prd-next .prd-studios-heading").TextContent);
    }

    [Fact]
    public void NoUpcomingClasses_KeepsTheCaption_WithTheEmptyLine()
    {
        var cut = Render<PractitionerDetail>(p => p.Add(c => c.Practitioner, Row(classes: Array.Empty<PractitionerClassDto>())));

        Assert.Empty(cut.FindAll(".prd-row"));
        Assert.Single(cut.FindAll(".prd-next .prd-empty"));
    }
}
