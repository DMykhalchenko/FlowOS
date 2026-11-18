using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PlatformContentPublicPageTests : FlowOSTestContext
{
    private readonly FakePublicPlatformContentClient _contentClient = new();
    private readonly FakePractitionerClient _practitionerClient = new();

    public PlatformContentPublicPageTests()
    {
        Services.AddSingleton<IPublicPlatformContentClient>(_contentClient);
        Services.AddSingleton<IPractitionerClient>(_practitionerClient);
    }

    // #10732 (audit class К5) — a failed read is an error with a retry, never «not found»; the retry shows the page once the read works.
    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_NotNotFound_ThenTheRetryShowsThePage()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([new ContentBlockDto(Guid.NewGuid(), 1, "RichText", null, null, "## Our story", null, null, null, null, null, null, null, null, null)]);
        _contentClient.FailingReads = 1;

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "someone")
            .Add(c => c.PageSlug, "about"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.Empty(cut.FindAll(".pub-not-found"));

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Contains("<h2>Our story</h2>", cut.Markup));
    }

    [Fact]
    public void RichTextBlock_RendersMarkdownAsSafeHtml_NotRawSource()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([new ContentBlockDto(Guid.NewGuid(), 1, "RichText", null, null, "## Our story", null, null, null, null, null, null, null, null, null)]);

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "someone")
            .Add(c => c.PageSlug, "about"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("<h2>Our story</h2>", cut.Markup);
            Assert.DoesNotContain("## Our story", cut.Markup);
        });
    }

    [Theory]
    [InlineData(1, "pub-content-h2")]
    [InlineData(2, "pub-content-h2")]
    [InlineData(3, "pub-content-h3")]
    [InlineData(4, "pub-content-h4")]
    public void HeadingBlock_RendersDedicatedHeadingClass_NotHandRolledMarkupString(int level, string expectedClass)
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([new ContentBlockDto(Guid.NewGuid(), 1, "Heading", "Section Title", level, null, null, null, null, null, null, null, null, null, null)]);

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "someone")
            .Add(c => c.PageSlug, "about"));

        cut.WaitForAssertion(() => Assert.Contains(expectedClass, cut.Markup));
    }

    // #3780 — the back-to-author link is labelled with the author's DISPLAY NAME, not the ActorSlug
    // route parameter. Distinct slug/name values so a fix that merely stopped duplicating the slug
    // (without switching to the profile's name) would still fail this.
    [Fact]
    public void BackLink_IsLabelledWithDisplayName_NotTheSlug()
    {
        _practitionerClient.Profile = MakeProfile("testova-praktykynia", "Тестова Практикиня");
        _contentClient.Page = MakePage([]);

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "testova-praktykynia")
            .Add(c => c.PageSlug, "about"));

        cut.WaitForAssertion(() =>
        {
            var back = cut.Find("a.pub-content-back");
            Assert.Equal("‹ Тестова Практикиня", back.TextContent);
            Assert.Equal("/p/testova-praktykynia", back.GetAttribute("href"));
        });
    }

    // #4849 — the Share key must actually invoke the copy-link module, matching the practitioner
    // profile's own Share behaviour (#2450) and the tenant sibling route's.
    [Fact]
    public void ShareButton_InvokesTheShareModule_AndShowsCopiedFeedback()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([]);
        var shareModule = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        shareModule.Setup<string>("shareOrCopy", _ => true).SetResult("copied");

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "someone")
            .Add(c => c.PageSlug, "about"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-content-share")));
        cut.Find(".pub-content-share").Click();

        cut.WaitForAssertion(() => Assert.Contains("Copied", cut.Find(".pub-content-share").TextContent));
    }

    [Fact]
    public void UnknownProfile_ShowsStyledNotFound()
    {
        _practitionerClient.Profile = null;

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "nobody")
            .Add(c => c.PageSlug, "about"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("pub-not-found", cut.Markup);
            Assert.Contains("could not be found", cut.Markup);
            Assert.Contains("Back to home", cut.Find(".pub-not-found a").TextContent);
        });
    }

    [Fact]
    public void UnpublishedOrMissingPage_ShowsStyledNotFound()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = null;

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "someone")
            .Add(c => c.PageSlug, "missing"));

        cut.WaitForAssertion(() => Assert.Contains("pub-not-found", cut.Markup));
    }

    private static PublicPractitionerProfileDto MakeProfile(string slug, string displayName = "Someone") =>
        new(Guid.NewGuid(), Guid.NewGuid(), displayName, slug, [], [], null);

    // #4843 — the head block below is the whole subject of this group. Every one of these renders
    // HeadOutlet alongside the page, because <HeadContent> and <PageTitle> are otherwise invisible to
    // bUnit's markup; the same shape the sibling route's tests use (PublicContentPageTests).
    private IRenderedComponent<Bunit.Rendering.ContainerFragment> RenderWithHead(string actorSlug = "someone", string pageSlug = "about")
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        return Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<PlatformContentPublicPage>(1);
            builder.AddAttribute(2, nameof(PlatformContentPublicPage.ActorSlug), actorSlug);
            builder.AddAttribute(3, nameof(PlatformContentPublicPage.PageSlug), pageSlug);
            builder.CloseComponent();
        });
    }

    // The host typed a meta title and the document title ignored it, rendering "About — FlowOS" instead.
    // Asserting the exact string also pins the removal of the platform suffix: a fix that merely started
    // reading MetaTitle but kept appending "— FlowOS" still fails here.
    [Fact]
    public void DocumentTitle_UsesMetaTitle_WithNoPlatformSuffix()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([], metaTitle: "Yoga for beginners in Kyiv");

        var cut = RenderWithHead();

        cut.WaitForAssertion(() => Assert.Equal("Yoga for beginners in Kyiv", cut.Find("title").TextContent));
    }

    // og:image was never emitted on this route at all — the field was editable, carried in the DTO, and
    // consumed by nothing. Both meta text fields are left null here on purpose: under the old gate that
    // was the case where the entire head block was skipped, so an og:image fix that stayed inside the
    // gate would still fail.
    [Fact]
    public void OgImage_IsEmitted_EvenWhenNoMetaTextFieldsAreSet()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([], ogImageUrl: "https://example.com/og.jpg");

        var cut = RenderWithHead();

        cut.WaitForAssertion(() =>
            Assert.Equal("https://example.com/og.jpg", cut.Find("meta[property='og:image']").GetAttribute("content")));
    }

    // A page with no SEO fields filled used to emit no description and no og:title whatsoever, because
    // the fallbacks to Title lived INSIDE a gate that only opened when one of the two fields was set.
    [Fact]
    public void DescriptionAndOgTitle_FallBackToPageTitle_WhenNoSeoFieldsAreSet()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([]);

        var cut = RenderWithHead();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("About", cut.Find("meta[name='description']").GetAttribute("content"));
            Assert.Equal("About", cut.Find("meta[property='og:title']").GetAttribute("content"));
        });
    }

    // The second half of the defect, and the reason absence is read as IsNullOrWhiteSpace rather than
    // `is not null`: an emptied textbox is stored as "" rather than null (UpdatePlatformContentPageCommand
    // passes the raw string to SeoMetadata, which does not normalize). Under the old code "" both opened
    // the gate and defeated the `?? Title` fallback inside it, so the page emitted an empty description.
    [Fact]
    public void EmptyStringMetaFields_AreTreatedAsUnset_NotAsAnEmptyDescription()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([], metaTitle: "  ", metaDescription: "");

        var cut = RenderWithHead();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("About", cut.Find("meta[name='description']").GetAttribute("content"));
            Assert.Equal("About", cut.Find("title").TextContent);
        });
    }

    // #4845 — MetaDescription blank, but the page has a RichText block: description/og:description
    // derive from an excerpt of that block, not from a repeat of the title.
    [Fact]
    public void Description_DerivesFromFirstRichTextBlock_WhenMetaDescriptionUnset()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([new ContentBlockDto(Guid.NewGuid(), 1, "RichText", null, null, "## A calm space\n\nWe teach vinyasa and restorative practice.", null, null, null, null, null, null, null, null, null)]);

        var cut = RenderWithHead();

        cut.WaitForAssertion(() =>
            Assert.Equal("A calm space We teach vinyasa and restorative practice.", cut.Find("meta[name='description']").GetAttribute("content")));
    }

    // #4845 — no explicit OgImageUrl, but the page has an image block: og:image is the block's own
    // media ref, made absolute, never omitted.
    [Fact]
    public void OgImage_DerivesFromFirstImageBlock_WhenNoExplicitOgImageUrl()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([new ContentBlockDto(Guid.NewGuid(), 1, "Image", null, null, null, null, null, null, null, null, "p.abc.def", "A photo", null, null)]);

        var cut = RenderWithHead();

        cut.WaitForAssertion(() =>
            Assert.EndsWith("/media/p.abc.def", cut.Find("meta[property='og:image']").GetAttribute("content"), StringComparison.Ordinal));
    }

    // #4845 — neither an explicit image nor an image block: the card is never actually imageless, it
    // falls back to the platform's default share asset.
    [Fact]
    public void OgImage_FallsBackToPlatformDefault_WhenNothingDerivable()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([]);

        var cut = RenderWithHead();

        cut.WaitForAssertion(() =>
            Assert.EndsWith("/brand/og-default.png", cut.Find("meta[property='og:image']").GetAttribute("content"), StringComparison.Ordinal));
    }

    // Parity with the sibling tenant route /pages/{TenantSlug}/{Slug}, which has carried all of this
    // since #3757 — the asymmetry was written down in three specs and fixed in none of them.
    [Fact]
    public void EmitsCanonicalOgUrlAndTwitterCard_MatchingTheTenantSiblingRoute()
    {
        _practitionerClient.Profile = MakeProfile("someone");
        _contentClient.Page = MakePage([], metaDescription: "What I teach and how");

        var cut = RenderWithHead("someone", "about");

        cut.WaitForAssertion(() =>
        {
            var canonical = cut.Find("link[rel='canonical']").GetAttribute("href");
            Assert.EndsWith("/p/someone/pages/about", canonical);
            Assert.Equal(canonical, cut.Find("meta[property='og:url']").GetAttribute("content"));
            Assert.Equal("summary", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
            Assert.Equal("About", cut.Find("meta[name='twitter:title']").GetAttribute("content"));
            Assert.Equal("What I teach and how", cut.Find("meta[name='twitter:description']").GetAttribute("content"));
            Assert.Equal("What I teach and how", cut.Find("meta[property='og:description']").GetAttribute("content"));
        });
    }

    // Builds the DTO the way production `PublicContentPageDto.From` does — via SeoMetadata.Effective
    // over the page's own blocks — so a test fixture cannot drift from what the real derivation emits.
    private static PublicContentPageDto MakePage(
        IReadOnlyList<ContentBlockDto> blocks,
        string? metaTitle = null,
        string? metaDescription = null,
        string? ogImageUrl = null)
    {
        var seo = SeoMetadata.Create(metaTitle, metaDescription, ogImageUrl).Effective(
            "About",
            blocks.FirstOrDefault(b => b.BlockType == "RichText")?.Markdown,
            blocks.FirstOrDefault(b => b.BlockType == "Image")?.ImageMediaRef);

        return new("about", "About", blocks, seo.Title, seo.Description, seo.OgImageUrl, seo.OgImageMediaRef, DateTimeOffset.UtcNow);
    }

    private sealed class FakePublicPlatformContentClient : IPublicPlatformContentClient
    {
        public PublicContentPageDto? Page { get; set; }
        public IReadOnlyList<PublicContentPageLink> Links { get; set; } = [];

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(Page);
        }

        public Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(Links);
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public PublicPractitionerProfileDto? Profile { get; set; }

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => Task.FromResult(Profile);
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();


        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
