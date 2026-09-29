using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class EditPlatformContentPageTests : FlowOSTestContext
{
    private readonly FakePlatformContentAdminClient _client = new();
    private readonly Guid _actorId = Guid.NewGuid();
    private readonly Guid _pageId = Guid.NewGuid();

    public EditPlatformContentPageTests()
    {
        _client.Page = MakePage(_pageId, "draft-page", "Draft Page", "Draft");
        Services.AddSingleton<IPlatformContentAdminClient>(_client);
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient());
    }

    // #5122 — the editor hands Закрити · Guide · Save to ShellDockState instead of drawing its own
    // dock, so what these tests must read is the dock CONTRACT the shell consumes, not this component's
    // markup. Same shape CreateClientPageTests already uses.
    private IReadOnlyList<string> DockKeyLabels() =>
        Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label).ToList();

    private DockKey PrimaryDockKey() =>
        Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => k.Kind == DockKeyKind.Primary);

    [Fact]
    public void RendersInEnglish_WhenCultureIsEnglish()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            var cut = RenderPage();

            // #5122 — the keys live on the shell dock now, so they are NOT in this component's markup.
            // Asserting on Markup here would fail for the right reason today and, once someone "fixed" it
            // by matching any occurrence of the word, pass on the page title instead.
            cut.WaitForAssertion(() => Assert.Contains("Close", DockKeyLabels()));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void RendersInUkrainian_WhenCultureIsUkrainian()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Contains("Закрити", DockKeyLabels()));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // #5117 — the Guide key (`Localizer["PlatformContentEditor.Guide"]`, AdminResource,
    // distinct from FlowDock's shared `Common.Guide`) had its uk.resx entry left as the literal English
    // word "Guide" while every sibling key on the same dock (Close, DockAria, ...) was translated. Asserts
    // the resolved uk WORD, not merely that the key resolves to something — a check that only proved the
    // key exists would pass against the very defect this guards (the key existed; its uk value was wrong).
    [Fact]
    public void DockGuideKey_ResolvesToTheUkrainianWord_NotTheEnglishLiteral()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            var cut = RenderPage();

            // The dock is entered from OnAfterRender, so wait for it rather than reading it immediately —
            // and wait on the DOCK, not on cut.Markup: «Закрити» left this component's markup with the
            // key itself.
            cut.WaitForAssertion(() => Assert.Contains("Закрити", DockKeyLabels()));

            // #5122 moved this key from the page's own dock to the shell's, so it is no longer in this
            // component's markup at all — the assertion follows it to the dock CONTRACT rather than
            // chasing a new selector. The tooltip travels with it: DockKey gained a Title for exactly
            // this case, because a permanently disabled key with no explanation is worse than no key,
            // and the move would otherwise have silently deleted the string #5117 had just translated.
            var guide = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Single(k => !k.Enabled);
            Assert.Equal("Довідка", guide.Label);
            Assert.Equal("Довідка — скоро", guide.Title);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    // #6593 — the badge rendered _page.Status directly, so a Ukrainian teacher read «Draft» and «Published».
    [Theory]
    [InlineData("Draft", "Чернетка")]
    [InlineData("Published", "Опубліковано")]
    [InlineData("Archived", "Архів")]
    public void StatusBadge_ShowsTheUkrainianWord_NotTheRawEnumName(string status, string expected)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            _client.Page = MakePage(_pageId, "draft-page", "Draft Page", status);

            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Equal(expected, cut.Find(".ch-status").TextContent.Trim()));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void ChangingSlug_ShowsWarning_AndBlocksSaveUntilAcknowledged()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("draft-page", cut.Markup));

        cut.Find("input[name='page-slug']").Change("new-slug");

        cut.WaitForAssertion(() => Assert.False(PrimaryDockKey().Enabled));

        var checkbox = cut.Find(".ch-slug-warn input[type='checkbox']");
        checkbox.Change(true);

        cut.WaitForAssertion(() => Assert.True(PrimaryDockKey().Enabled));
    }

    [Fact]
    public void SeoPreview_ShowsRealActorSlug_NotThePlaceholder()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("draft-page", cut.Markup));

        var url = cut.Find(".seopv-serp-url");
        Assert.Contains("practitioner", url.TextContent);
        Assert.Empty(cut.FindAll(".seopv-placeholder"));
    }

    [Fact]
    public void ClickingArchive_RequiresExplicitConfirm_BeforeCallingClient()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("draft-page", cut.Markup));

        var archiveButton = cut.FindAll("button").First(b => b.TextContent.Contains("Archive"));
        archiveButton.Click();

        cut.WaitForAssertion(() => Assert.False(_client.ArchiveCalled));
        Assert.Contains("ch-secondary-confirm", cut.Markup);

        var yesButton = cut.FindAll("button").First(b => b.TextContent.Contains("Yes"));
        yesButton.Click();

        cut.WaitForAssertion(() => Assert.True(_client.ArchiveCalled));
    }

    [Fact]
    public void ClickingArchive_ThenNo_DoesNotCallClient()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("draft-page", cut.Markup));

        var archiveButton = cut.FindAll("button").First(b => b.TextContent.Contains("Archive"));
        archiveButton.Click();

        cut.WaitForAssertion(() => Assert.Contains("ch-secondary-confirm", cut.Markup));

        var noButton = cut.FindAll("button").First(b => b.TextContent.Contains("No"));
        noButton.Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("ch-secondary-confirm", cut.Markup));
        Assert.False(_client.ArchiveCalled);
    }

    // #4846 — manual URL entry stays the fallback for an externally-hosted asset.
    [Fact]
    public void OgImageUrl_ManualEntry_StillWorks()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("draft-page", cut.Markup));

        cut.Find("input[name='page-og-image']").Change("https://example.test/hand-typed.png");

        cut.WaitForAssertion(() =>
            Assert.Equal("https://example.test/hand-typed.png", cut.Find("input[name='page-og-image']").GetAttribute("value")));
    }

    // #4846 — same picker as the admin editor: uploading writes the client's returned URL into the field.
    [Fact]
    public void OgImagePicker_Upload_SetsOgImageUrlField()
    {
        _client.UploadedOgImageUrl = "/media/p.freshupload.xyz";
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("draft-page", cut.Markup));

        cut.FindComponent<InputFile>()
            .UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "og.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.UploadOgImageCalled);
            Assert.Equal("/media/p.freshupload.xyz", cut.Find("input[name='page-og-image']").GetAttribute("value"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<EditPlatformContentPage>(pb => pb.Add(c => c.Id, _pageId)));
    }

    private static ContentPageDto MakePage(Guid id, string slug, string title, string status) => new(
        id, slug, title, [], null, null, null, status, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private sealed class FakePlatformContentAdminClient : IPlatformContentAdminClient
    {
        public ContentPageDto? Page { get; set; }
        public bool ArchiveCalled { get; private set; }

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => Task.FromResult(Page);

        public Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageAsync(PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
        {
            Page = Page! with { Title = title, OgImageUrl = ogImageUrl };
            return Task.FromResult(Page);
        }

        public string UploadedOgImageUrl { get; set; } = "/media/p.uploaded.ref";
        public bool UploadOgImageCalled { get; private set; }

        public Task<string> UploadOgImageAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
        {
            UploadOgImageCalled = true;
            return Task.FromResult(UploadedOgImageUrl);
        }

        public Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct)
        {
            Page = Page! with { Slug = slug };
            return Task.FromResult(Page);
        }

        public Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
        {
            ArchiveCalled = true;
            Page = Page! with { Status = "Archived" };
            return Task.FromResult(Page);
        }
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow));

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
            => throw new NotSupportedException();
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

        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PracticeQualitiesDto?>(new PracticeQualitiesDto([]));
    }
}
