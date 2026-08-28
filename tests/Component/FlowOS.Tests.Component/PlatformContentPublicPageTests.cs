using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Practitioner;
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
        _practitionerClient.Profile = MakeProfile("marharyta-mykhalchenko", "Маргарита Михальченко");
        _contentClient.Page = MakePage([]);

        var cut = Render<PlatformContentPublicPage>(p => p
            .Add(c => c.ActorSlug, "marharyta-mykhalchenko")
            .Add(c => c.PageSlug, "about"));

        cut.WaitForAssertion(() =>
        {
            var back = cut.Find("a.pub-content-back");
            Assert.Equal("← Маргарита Михальченко", back.TextContent);
            Assert.Equal("/p/marharyta-mykhalchenko", back.GetAttribute("href"));
        });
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

    private static PublicContentPageDto MakePage(IReadOnlyList<ContentBlockDto> blocks) =>
        new("about", "About", blocks, null, null, null, DateTimeOffset.UtcNow);

    private sealed class FakePublicPlatformContentClient : IPublicPlatformContentClient
    {
        public PublicContentPageDto? Page { get; set; }
        public IReadOnlyList<PublicContentPageLink> Links { get; set; } = [];

        public Task<PublicContentPageDto?> GetPublishedPageAsync(PlatformActorId actorId, string pageSlug, CancellationToken ct)
            => Task.FromResult(Page);

        public Task<IReadOnlyList<PublicContentPageLink>> ListPublishedPagesAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(Links);
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {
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



        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
