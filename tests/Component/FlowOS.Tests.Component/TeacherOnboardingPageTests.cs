using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Onboarding;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class TeacherOnboardingPageTests : FlowOSTestContext
{
    private static readonly Guid ActorGuid = Guid.NewGuid();
    private static readonly Guid ProfileGuid = Guid.NewGuid();

    public TeacherOnboardingPageTests()
    {
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient());
        Services.AddSingleton<IDisciplineTaxonomyReader>(new FakeTaxonomyReader());
        Services.AddScoped<PractitionerGateState>();
    }

    [Fact]
    public async Task SubmitButton_DisabledUntilAtLeastOneDisciplineSelected()
    {
        var authState = BuildAuthState();
        var cut = Render<TeacherOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.Find("button.ob-btn--primary") is not null);

        var btn = cut.Find("button.ob-btn--primary");
        Assert.True(btn.HasAttribute("disabled"));
    }

    [Fact]
    public async Task SubmitButton_EnabledAfterSelectingDiscipline()
    {
        var authState = BuildAuthState();
        var cut = Render<TeacherOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("input[type=checkbox]").Count > 0);

        cut.Find("input[type=checkbox]").Change(true);

        Assert.False(cut.Find("button.ob-btn--primary").HasAttribute("disabled"));
    }

    [Fact]
    public async Task RendersAllTaxonomyEntries_AsCheckboxes()
    {
        var authState = BuildAuthState();
        var cut = Render<TeacherOnboardingPage>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("input[type=checkbox]").Count > 0);

        Assert.Equal(3, cut.FindAll("input[type=checkbox]").Count);
    }

    private static Task<AuthenticationState> BuildAuthState()
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, "Teacher Bob"),
            new Claim(ClaimTypes.Role, "Teacher"),
            new Claim("platform_actor_id", ActorGuid.ToString())
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return Task.FromResult(new AuthenticationState(user));
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {
        private static readonly PractitionerProfileDto EmptyProfile = new(
            ProfileGuid, ActorGuid, "Teacher Bob", "teacher-bob", "Draft", null, [], []);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto?>(EmptyProfile);

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct)
            => Task.FromResult<PublicPractitionerProfileDto?>(null);

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy()
            => [];

        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken ct)
            => Task.FromResult(EmptyProfile);

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PracticeQualitiesDto?>(null);
    }

    private sealed class FakeTaxonomyReader : IDisciplineTaxonomyReader
    {
        private static readonly IReadOnlyList<DisciplineTaxonomyEntry> Entries =
        [
            new DisciplineTaxonomyEntry("Hatha Yoga", "Earth"),
            new DisciplineTaxonomyEntry("Vinyasa", "Wood"),
            new DisciplineTaxonomyEntry("Yin", "Metal")
        ];

        public bool TryGetElement(string disciplineName, out string element)
        {
            var entry = Entries.FirstOrDefault(e =>
                string.Equals(e.Name, disciplineName, StringComparison.OrdinalIgnoreCase));
            element = entry?.Element ?? string.Empty;
            return entry is not null;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => Entries;
    }
}
