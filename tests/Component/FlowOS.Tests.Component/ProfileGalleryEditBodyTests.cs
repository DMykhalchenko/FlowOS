using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2324 — retargeted from the retired /practitioner/media-library page (MediaLibraryPageTests) to the
// extracted Profile §4a edit-form drum body. Same upload/remove/12-cap logic, now behind the canon
// Gallery drum (Editable=true) instead of a flat .ml-grid, plus the stuck-loading and role="alert" fixes.
public sealed class ProfileGalleryEditBodyTests : FlowOSTestContext
{
    private readonly PlatformActorId _actorId = new(Guid.NewGuid());
    private readonly FakePractitionerClient _client;

    public ProfileGalleryEditBodyTests()
    {
        _client = new FakePractitionerClient(_actorId);
        Services.AddSingleton<IPractitionerClient>(_client);
    }

    [Fact]
    public void GalleryRefs_RenderAsThumbImages_UnderTheGalleryDrum()
    {
        _client.GalleryRefs = ["p.abc.def1", "p.abc.def2"];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".gallery-img")));

        Assert.Equal(2, cut.FindAll(".gallery-img").Count);
        Assert.All(cut.FindAll(".gallery-img"), img => Assert.StartsWith("/media/", img.GetAttribute("src")));
    }

    [Fact]
    // #2662 — the file input belongs to FlowUpload now, not to the gallery. That is the whole change: there is
    // ONE upload control, so there is one input, one class, one place the traps are solved.
    public void FileInput_BelongsToFlowUpload()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.Find("input[type=file]");
        Assert.Contains("fu-input", input.ClassName ?? string.Empty);
    }

    // #2821 — THE ::deep IS REQUIRED, and #2662's removal of it was the bug.
    //
    // #2662 believed that once FlowUpload OWNED the input, a plain scoped `.fu-input {}` would reach it and
    // `::deep` could go. It cannot: `<InputFile>` is a CHILD COMPONENT whatever component hosts it, and Blazor
    // CSS isolation never stamps the host's `b-*` scope on the <input> InputFile renders — so `.fu-input[b-…]`
    // matched NOTHING and the raw "Choose File" chrome showed live on every platform, next to the canon
    // "+ Add photo" trigger. Ownership was never the axis; being rendered by a child component is. The old
    // test asserted the CSS *shape* (a plain rule, no ::deep) and never that the input was actually hidden, so
    // it stayed green while the control was visibly broken. The hide must reach through `::deep` from the
    // scope-carrying `.fu` ancestor.
    [Fact]
    public void TheInputIsHiddenThroughDeep_BecauseInputFileIsAChildComponent()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowUpload.razor.css"));

        Assert.Contains(".fu ::deep .fu-input", css);
        Assert.Contains("opacity: 0", css);
    }

    [Fact]
    public void ThumbCss_UsesTheWashiGradient_NotAFlatFill()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "Gallery.razor.css"));

        Assert.Contains("linear-gradient(135deg, var(--paper-deep), var(--paper-2))", css);
    }

    [Fact]
    public void UnresolvableActorId_DoesNotStayLoadingForever()
    {
        // #2324 fix: the retired page's early `return` on an unresolved actor id skipped setting
        // _loading = false, so the skeleton spun forever. No PlatformActorId claim here reproduces that.
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProfileGalleryEditBody>());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".pge-loading")));
    }

    [Fact]
    public void UploadSuccess_AddsItem_ToTheDrum()
    {
        _client.GalleryRefs = [];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".gallery-img")));
    }

    // #2487: client-side rejections (too large / wrong type — the user's own input, actionable) and
    // server-side failures (unresolved actor / unexpected exception — not the user's fault) were
    // collapsed into one "-error" banner; the user couldn't tell which of the two they could act on.
    // Too-large/invalid-type are now "warning" tone; a genuine server failure stays "error" tone —
    // see UploadWithUnresolvableActor_ShowsErrorBanner_InsteadOfSilentReturn below for that side.
    [Fact]
    public void UploadTooLarge_ShowsWarningAsAlert_NotStatus()
    {
        _client.GalleryRefs = [];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        var oversized = new byte[11 * 1024 * 1024];
        input.UploadFiles(InputFileContent.CreateFromBinary(oversized, "huge.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
        Assert.Empty(cut.FindAll(".gallery-img"));
    }

    [Fact]
    public void UploadInvalidType_ShowsWarningAsAlert()
    {
        _client.GalleryRefs = [];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "doc.pdf", contentType: "application/pdf"));

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            Assert.Contains("flow-inline-message-warning", alert.ClassName);
        });
    }

    // #2487 — the actual reported bug: an unresolvable actor at upload time was a bare `return`, so the
    // spinner just stopped with zero feedback, indistinguishable from nothing having happened. This
    // reaches that path via the same "no PlatformActorId claim" identity UnresolvableActorId_... above
    // uses — the gallery UI still renders (it isn't gated on actor presence), so an attempted upload
    // hits the fixed branch.
    [Fact]
    public void UploadWithUnresolvableActor_ShowsErrorBanner_InsteadOfSilentReturn()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProfileGalleryEditBody>());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.FindComponent<InputFile>();
        input.UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "photo.jpg", contentType: "image/jpeg"));

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find("[role=alert]");
            // Server-side condition, not the user's fault — error tone, not warning.
            Assert.Contains("flow-inline-message-error", alert.ClassName);
        });
    }

    // #2487: InputFile has no typed Disabled parameter (only OnChange/AdditionalAttributes/Element —
    // verified via reflection), so `disabled="@(...)"` on it rendered unconditionally regardless of the
    // expression's value. The native input must never carry a disabled attribute; the label is the real
    // disable surface instead (gallery-add-label--disabled, styled pointer-events:none).
    [Fact]
    public void FileInput_NeverCarriesADisabledAttribute()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.Find("input[type=file]");
        Assert.Null(input.GetAttribute("disabled"));
    }

    [Fact]
    public void RemoveSuccess_RemovesItem_FromTheDrum()
    {
        _client.GalleryRefs = ["p.abc.def1"];
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".gallery-remove-btn")));

        cut.Find(".gallery-remove-btn").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".gallery-img")));
    }

    [Fact]
    public void MaxItemsReached_HidesAddTile_ShowsMaxNotice()
    {
        _client.GalleryRefs = [.. Enumerable.Range(0, 12).Select(i => $"p.abc.def{i}")];
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(12, cut.FindAll(".gallery-img").Count));
        Assert.Empty(cut.FindAll("input[type=file]"));
        Assert.NotEmpty(cut.FindAll(".gallery-max-notice"));
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ProfileGalleryEditBody>());
    }

    private sealed class FakePractitionerClient(PlatformActorId actorId) : IPractitionerClient
    {
        public List<string> GalleryRefs { get; set; } = ["p.abc.def1", "p.abc.def2"];

        private PractitionerProfileDto Profile() => new(
            Guid.NewGuid(), actorId.Value, "Daria Koval", "daria-koval", "Active",
            Disciplines: [],
            GalleryRefs: GalleryRefs,
            Location: null,
            Bio: null,
            CreatedAtUtc: DateTimeOffset.UtcNow);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId id, CancellationToken ct) =>
            Task.FromResult<PractitionerProfileDto?>(Profile());

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId id, string contentType, Stream stream, long size, CancellationToken ct)
        {
            GalleryRefs = [.. GalleryRefs, $"p.abc.new{GalleryRefs.Count}"];
            return Task.FromResult(Profile());
        }

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId id, string itemRef, CancellationToken ct)
        {
            GalleryRefs = [.. GalleryRefs.Where(r => r != itemRef)];
            return Task.FromResult(Profile());
        }

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId id, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct) =>
            throw new NotSupportedException();
        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId id, string city, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId id, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
