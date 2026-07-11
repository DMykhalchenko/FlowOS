using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PractitionerPublicProfileAuraTests : FlowOSTestContext
{
    private readonly FakePublicProfileClient _client = new();

    public PractitionerPublicProfileAuraTests()
    {
        Services.AddSingleton<IPractitionerClient>(_client);
        Services.AddSingleton<IFollowClient>(new NullFollowClient());
    }

    private sealed class NullFollowClient : IFollowClient
    {
        public Task<bool> IsFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingTeacherAsync(PlatformActorId student, PlatformActorId teacher, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingStudioAsync(PlatformActorId student, TenantId studio, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingStudioAsync(PlatformActorId student, TenantId studio, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<bool> IsFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task SetFollowingActorAsync(PlatformActorId follower, PlatformActorId followed, bool follow, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Theory]
    [InlineData("wood")]
    [InlineData("fire")]
    [InlineData("earth")]
    [InlineData("metal")]
    [InlineData("water")]
    public void AuraRenders_WithExpectedElementClass(string element)
    {
        _client.Profile = MakeProfile("slug", element.Substring(0, 1).ToUpper() + element.Substring(1), element);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
            Assert.NotEmpty(cut.FindAll($".pub-aura--{element}")));
    }

    [Fact]
    public void AuraAbsent_WhenNoDisciplines()
    {
        _client.Profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Teacher", "slug", null, [], []);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".pub-aura")));
    }

    [Fact]
    public void PracticeQualitiesBlock_NotRendered_OnPublicPage()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-aura--wood"));
            Assert.Empty(cut.FindAll(".pq-row"));
        });
    }

    // #2189: the Follow toggle is auth-gated — an anonymous viewer (no AuthState) never sees it.
    [Fact]
    public void FollowButton_Absent_WhenAnonymous()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".pub-plate"));      // toolbar renders
            Assert.Empty(cut.FindAll(".pub-ak[aria-pressed]")); // but the Follow toggle does not
        });
    }

    // #2450 — the Share key must actually do something (native share / clipboard copy), not silently
    // no-op despite carrying the emphasized primary treatment.
    [Fact]
    public void ShareButton_InvokesTheShareModule_AndShowsCopiedFeedback()
    {
        _client.Profile = MakeProfile("slug", "Vinyasa", "wood");
        var shareModule = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        shareModule.Setup<string>("shareOrCopy", _ => true).SetResult("copied");

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-ak-prim")));
        cut.Find(".pub-ak-prim").Click();

        cut.WaitForAssertion(() => Assert.Contains("Copied", cut.Find(".pub-ak-prim").TextContent));
    }

    [Fact]
    public void ShowsAvatarImage_WhenAvatarRefPresent()
    {
        _client.Profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Teacher", "slug",
            "p.abc.def",
            [new DisciplineDto("Vinyasa", "Yoga", "Wood")], []);

        var cut = Render<PractitionerPublicProfilePage>(p => p.Add(c => c.Slug, "slug"));

        cut.WaitForAssertion(() =>
        {
            var img = cut.Find("img.pub-av-img");
            Assert.Equal("/media/p.abc.def", img.GetAttribute("src"));
        });
    }

    private static PublicPractitionerProfileDto MakeProfile(string slug, string disciplineName, string element) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Teacher Daria", slug, null,
            [new DisciplineDto(disciplineName, "Yoga", char.ToUpper(element[0]) + element[1..])], []);

    private sealed class FakePublicProfileClient : IPractitionerClient
    {
        public PublicPractitionerProfileDto? Profile { get; set; }

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto?>(null);
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PracticeQualitiesDto?>(null);
    }
}
