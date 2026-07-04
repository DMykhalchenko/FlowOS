using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2018 — the media/image pipeline read as broken: the InputFile's hidden-input CSS rule lacked
// ::deep (same #1331 gotcha as Profile's avatar upload — InputFile renders in its own isolation
// scope), so the raw native file control stayed visible next to "+ Add photo".
public sealed class MediaLibraryPageTests : FlowOSTestContext
{
    private readonly PlatformActorId _actorId = new(Guid.NewGuid());

    public MediaLibraryPageTests()
    {
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient(_actorId));
    }

    [Fact]
    public void FileInput_KeepsMlFileInputClass_SoScopedDeepCssCanHideIt()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));

        var input = cut.Find("input[type=file]");
        Assert.Contains("ml-file-input", input.ClassName ?? string.Empty);
    }

    [Fact]
    public void GalleryRefs_RenderAsThumbImages_UnderTheMlThumbWrapper()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ml-thumb-img")));

        Assert.Equal(2, cut.FindAll(".ml-thumb-img").Count);
        Assert.All(cut.FindAll(".ml-thumb-img"), img => Assert.StartsWith("/media/", img.GetAttribute("src")));
    }

    [Fact]
    public void FileInputCss_HidesViaDeep_NotAPlainScopedRule()
    {
        // bUnit doesn't apply real CSS, so this guards the source directly against the exact
        // regression: without ::deep, the hide rule never reaches InputFile's own isolation scope.
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner",
            "MediaLibraryPage.razor.css"));

        Assert.Contains("::deep .ml-file-input", css);
    }

    [Fact]
    public void ThumbCss_UsesTheWashiGradient_NotAFlatFill()
    {
        var css = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner",
            "MediaLibraryPage.razor.css"));

        Assert.Contains("linear-gradient(135deg, var(--paper-deep), var(--paper-2))", css);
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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MediaLibraryPage>());
    }

    private sealed class FakePractitionerClient(PlatformActorId actorId) : IPractitionerClient
    {
        private readonly PractitionerProfileDto _profile = new(
            Guid.NewGuid(), actorId.Value, "Daria Koval", "daria-koval", "Active",
            AvatarRef: null,
            Disciplines: [],
            GalleryRefs: ["p.abc.def1", "p.abc.def2"],
            Location: null,
            CreatedAtUtc: DateTimeOffset.UtcNow);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId id, CancellationToken ct) =>
            Task.FromResult<PractitionerProfileDto?>(_profile);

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
        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId id, string contentType, Stream stream, long size, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId id, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId id, string city, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId id, string contentType, Stream stream, long size, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId id, string itemRef, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId id, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
