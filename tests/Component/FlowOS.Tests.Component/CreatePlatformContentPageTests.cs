using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class CreatePlatformContentPageTests : FlowOSTestContext
{
    private readonly FakePlatformContentAdminClient _client = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public CreatePlatformContentPageTests()
    {
        Services.AddSingleton<IPlatformContentAdminClient>(_client);
    }

    [Fact]
    public void ValidSubmit_CreatesPage_ThenUpdatesWithBlocks_ThenNavigatesToEdit()
    {
        var cut = RenderPage();

        // #6501 — slug is not touched: the auto-derived value (from DeriveSlug, collapsed behind the
        // edit-link toggle) is what actually reaches CreateAsync on the path most users take.
        cut.Find("input[name='page-title']").Change("My First Article");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.True(_client.UpdateCalled);
            Assert.Equal("my-first-article", _client.CreatedSlug);
        });
    }

    // D52-M2 (#9665, layer 5) — the reduced preview beside the practitioner's editor; below 1024 px CSS does not draw it.
    [Fact]
    public void PreviewCard_FollowsTheTitleAndBlocks()
    {
        var cut = RenderPage();
        Assert.Contains("No blocks yet", cut.Find(".flow-create-summary").TextContent);

        cut.Find("input[name=page-title]").Change("My first lesson");
        cut.Find("textarea").Change("A short description for students.");

        var card = cut.Find(".flow-create-summary").TextContent;
        Assert.Contains("My first lesson", card);
        Assert.Contains("A short description for students.", card);
        Assert.DoesNotContain("No blocks yet", card);
    }

    [Fact]
    public void CreateFailure_ShowsInlineError_NotUnhandledException()
    {
        _client.ThrowOnCreate = new InvalidOperationException("content.slug_taken");

        var cut = RenderPage();
        cut.Find("input[name='page-title']").Change("Dup");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
    }

    // #13801 — both rules used to answer with .NET's built-in English.
    [Theory]
    [InlineData("uk", "", "Вкажіть назву.")]
    [InlineData("en", "", "Title is required.")]
    [InlineData("uk", "long", "Не більше ніж 300 символів.")]
    [InlineData("en", "long", "300 characters or fewer.")]
    public void InvalidTitle_AnswersInTheLanguageOfTheScreen(string culture, string title, string expected)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            BrowserCannotOrderFormFields();
            var cut = RenderPage();
            cut.Find("input[name='page-title']").Change(title.Length == 0 ? "" : new string('a', 301));
            cut.Find("form").Submit();

            cut.WaitForAssertion(() =>
            {
                Assert.Contains(expected, cut.Find("form").TextContent);
                Assert.DoesNotContain("The field", cut.Find("form").TextContent);
                Assert.DoesNotContain("field is required", cut.Find("form").TextContent);
            });
            Assert.False(_client.CreateCalled);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void RendersBlockEditor_ForAuthoringContentAtCreateTime()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("cbe-root", cut.Markup));
    }

    [Fact]
    public void DeriveSlug_TransliteratesCyrillicTitle_InsteadOfDerivingEmpty()
    {
        // #6501 — found live: the pre-existing ToSlug (`[^a-z0-9]+` strip) reduces an all-Cyrillic
        // Назва to an empty string, which made the new collapsed hint's "the link will appear once
        // you type a title" promise false for the common case on a Ukrainian-first product. Now
        // routed through the same derivation CreateLearningPathPage uses; since DEC-414 that is the one КМУ № 55 table, where a word-initial «й» is «y» («йоги» → «yohy»).
        var cut = RenderPage();

        cut.Find("input[name='page-title']").Change("Про мою практику йоги");

        cut.WaitForAssertion(() => Assert.Contains("pro-moiu-praktyku-yohy", cut.Markup));
    }

    [Fact]
    public void SlugField_HiddenByDefault_CollapsedRowShowsDerivedValue()
    {
        // #6501 — owner report: the slug field sat always-visible, competing with Назва, when the
        // auto-derived value is right for most titles. Collapsed by default; no page-slug input in
        // the DOM at all until the edit-link toggle is pressed.
        var cut = RenderPage();

        Assert.DoesNotContain("name=\"page-slug\"", cut.Markup);

        cut.Find("input[name='page-title']").Change("My First Article");

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("name=\"page-slug\"", cut.Markup);
            Assert.Contains("my-first-article", cut.Markup);
        });
    }

    [Fact]
    public void EditLinkToggle_RevealsSlugField_ManualEditOverridesDerivedValue()
    {
        var cut = RenderPage();

        cut.Find("input[name='page-title']").Change("My First Article");
        cut.Find("button.flow-btn-link").Click();

        var slugInput = cut.Find("input[name='page-slug']");
        Assert.Equal("my-first-article", slugInput.GetAttribute("value"));

        slugInput.Change("custom-link");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("custom-link", _client.CreatedSlug));
    }

    [Fact]
    public void SlugAutoToggle_DiscardsManualEdit_HandsSlugBackToDerivation()
    {
        // #6501 — mirrors CreateSlotPage.DisableManualEndOverride: turning the override back off hands
        // the value back to derivation immediately, discarding whatever the manual edit held.
        var cut = RenderPage();

        cut.Find("input[name='page-title']").Change("My First Article");
        cut.Find("button.flow-btn-link").Click();
        cut.Find("input[name='page-slug']").Change("custom-link");

        cut.Find("button.flow-btn-link").Click();

        Assert.DoesNotContain("name=\"page-slug\"", cut.Markup);
        Assert.Contains("my-first-article", cut.Markup);

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal("my-first-article", _client.CreatedSlug));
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
            .AddChildContent<CreatePlatformContentPage>());
    }

    private sealed class FakePlatformContentAdminClient : IPlatformContentAdminClient
    {
        public bool CreateCalled { get; private set; }
        public bool UpdateCalled { get; private set; }
        public string? CreatedSlug { get; private set; }
        public InvalidOperationException? ThrowOnCreate { get; set; }

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct)
        {
            if (ThrowOnCreate is not null) throw ThrowOnCreate;
            CreateCalled = true;
            CreatedSlug = slug;
            return Task.FromResult(new ContentPageDto(Guid.NewGuid(), slug, title, [], null, null, null, "Draft", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<ContentPageDto> UpdatePageAsync(PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
        {
            UpdateCalled = true;
            return Task.FromResult(new ContentPageDto(id, "slug", title, [], metaTitle, metaDescription, ogImageUrl, "Draft", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<string> UploadOgImageAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
