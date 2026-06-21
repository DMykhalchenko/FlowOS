using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class PractitionerProfileAvatarTests : FlowOSTestContext
{
    private static readonly Guid ActorGuid = Guid.NewGuid();
    private static readonly Guid ProfileGuid = Guid.NewGuid();

    private readonly FakeAvatarPractitionerClient _client;

    public PractitionerProfileAvatarTests()
    {
        _client = new FakeAvatarPractitionerClient();
        Services.AddSingleton<IPractitionerClient>(_client);
    }

    [Fact]
    public async Task ProfilePage_ShowsInitials_WhenNoAvatar()
    {
        _client.Profile = new PractitionerProfileDto(ProfileGuid, ActorGuid, "Daria Koval", "daria-koval", "Active", null, [], []);
        var cut = Render<ProfilePage>(p => p.AddCascadingValue(BuildAuthState()));

        await cut.WaitForStateAsync(() => cut.FindAll(".pp-avatar").Count > 0);

        Assert.NotEmpty(cut.FindAll(".pp-avatar"));
        Assert.Empty(cut.FindAll("img.pp-avatar-img"));
    }

    [Fact]
    public async Task ProfilePage_ShowsAvatarImage_WhenAvatarRefSet()
    {
        _client.Profile = new PractitionerProfileDto(ProfileGuid, ActorGuid, "Daria Koval", "daria-koval", "Active", "p.abc123.def456", [], []);
        var cut = Render<ProfilePage>(p => p.AddCascadingValue(BuildAuthState()));

        await cut.WaitForStateAsync(() => cut.FindAll("img.pp-avatar-img").Count > 0);

        var img = cut.Find("img.pp-avatar-img");
        Assert.Equal("/media/p.abc123.def456", img.GetAttribute("src"));
    }

    [Fact]
    public async Task ProfilePage_ShowsRemoveButton_OnlyWhenAvatarSet()
    {
        _client.Profile = new PractitionerProfileDto(ProfileGuid, ActorGuid, "Daria Koval", "daria-koval", "Active", "p.abc123.def456", [], []);
        var cut = Render<ProfilePage>(p => p.AddCascadingValue(BuildAuthState()));

        await cut.WaitForStateAsync(() => cut.FindAll(".pp-avatar-section").Count > 0);

        Assert.NotEmpty(cut.FindAll("button.pp-btn--destructive"));
    }

    [Fact]
    public async Task ProfilePage_AvatarFileInput_CarriesHiddenClass()
    {
        // Regression: #1331 — InputFile must carry pp-avatar-input so scoped CSS (::deep) can visually hide it.
        _client.Profile = new PractitionerProfileDto(ProfileGuid, ActorGuid, "Daria Koval", "daria-koval", "Active", null, [], []);
        var cut = Render<ProfilePage>(p => p.AddCascadingValue(BuildAuthState()));

        await cut.WaitForStateAsync(() => cut.FindAll(".pp-avatar-section").Count > 0);

        var input = cut.Find("input[type=file]");
        Assert.Contains("pp-avatar-input", input.ClassName ?? string.Empty);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public async Task ProfilePage_UploadAvatarAriaLabel_ResolvesLocalizationKey(string culture)
    {
        // Regression: #1331 — Profile.UploadAvatar was missing from resx; label showed raw key.
        var original = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
            _client.Profile = new PractitionerProfileDto(ProfileGuid, ActorGuid, "Daria Koval", "daria-koval", "Active", null, [], []);
            var cut = Render<ProfilePage>(p => p.AddCascadingValue(BuildAuthState()));

            await cut.WaitForStateAsync(() => cut.FindAll(".pp-avatar-label").Count > 0);

            var label = cut.Find(".pp-avatar-label");
            var ariaLabel = label.GetAttribute("aria-label") ?? string.Empty;
            Assert.NotEqual("Profile.UploadAvatar", ariaLabel);
            Assert.NotEmpty(ariaLabel);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = original;
        }
    }

    private static Task<AuthenticationState> BuildAuthState()
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, "Daria Koval"),
            new Claim(ClaimTypes.Role, "Teacher"),
            new Claim("platform_actor_id", ActorGuid.ToString())
        };
        return Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));
    }

    private sealed class FakeAvatarPractitionerClient : IPractitionerClient
    {
        public PractitionerProfileDto Profile { get; set; } =
            new(ProfileGuid, ActorGuid, "Daria Koval", "daria-koval", "Active", null, [], []);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto?>(Profile);

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct)
            => Task.FromResult<PractitionerProfileDto>(null!);
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct)
            => Task.FromResult(Profile);

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct)
            => Task.FromResult<PublicPractitionerProfileDto?>(null);

        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken ct)
            => Task.FromResult(Profile);

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<PracticeQualitiesDto?>(null);
    }
}
