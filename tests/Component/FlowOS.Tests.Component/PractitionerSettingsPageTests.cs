using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1890 — /practitioner/settings (new route) hosts the shared SettingsDrum (base + Дисципліни +
// Практика). Covers category rendering/switching and the retired sub-route redirects.
public sealed class PractitionerSettingsPageTests : FlowOSTestContext
{
    private readonly Task<AuthenticationState> _authState;

    public PractitionerSettingsPageTests()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        _authState = Task.FromResult(new AuthenticationState(user));

        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient());
        Services.AddSingleton<PractitionerGateState>();
        Services.AddSingleton<ShellGateState>();
        // "security" is the default category — SecuritySettingsBody needs both a UserManager (GetUserAsync
        // short-circuits to null so GetLoginsAsync/the store are never touched) and its own directly-injected
        // AuthenticationStateProvider (separate from the [CascadingParameter] every other page uses).
        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager());
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(_authState));
    }

    [Fact]
    public void NoActiveHardGate_DefaultsToSecurityCategory()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=tablist]")));
    }

    [Fact]
    public void SwitchingToPractice_RendersPracticeQualitiesBody()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=tablist]")));

        var practiceButton = cut.FindAll("button, a").FirstOrDefault(b => b.TextContent.Contains("Practice"));
        Assert.NotNull(practiceButton);
        practiceButton!.Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-state-panel", cut.Markup));
    }

    [Fact]
    public void DeepLink_ActiveDisciplines_OpensDisciplinesCategory()
    {
        var cut = RenderPage(activeQuery: "disciplines");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".chips")));
    }

    [Fact]
    public void DisciplinesCategory_BindsErrorAsExpression_NotLiteralString()
    {
        // Regression guard for the literal `Error="_error"` binding bug (would always render the
        // literal text "_error" instead of the field's value) — caught during #1890 review.
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "SettingsPage.razor"));
        Assert.DoesNotContain("Error=\"_error\"", markup);
        Assert.Contains("Error=\"@_error\"", markup);
    }

    [Fact]
    public void OldDisciplinesRoute_RedirectsToDrumWithActiveDisciplines()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, _authState)
            .AddChildContent<DisciplinesSettingsPage>());

        cut.WaitForAssertion(() => Assert.EndsWith("/practitioner/settings?active=disciplines", nav.Uri));
    }

    [Fact]
    public void OldPracticeRoute_RedirectsToDrumWithActivePractice()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, _authState)
            .AddChildContent<PracticeSettingsPage>());

        cut.WaitForAssertion(() => Assert.EndsWith("/practitioner/settings?active=practice", nav.Uri));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string? activeQuery = null)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        if (activeQuery is not null)
            nav.NavigateTo($"/practitioner/settings?active={activeQuery}");

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, _authState)
            .AddChildContent<SettingsPage>());
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, "Practitioner", "practitioner", "Active", null,
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, DateTimeOffset.UtcNow));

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

        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PracticeQualitiesDto?>(new PracticeQualitiesDto([]));
    }

    private sealed class FixedAuthStateProvider(Task<AuthenticationState> state) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => state;
    }

    // Minimal UserManager double — GetUserAsync short-circuits to null so the store is never touched.
    private sealed class FakeUserManager() : UserManager<FlowOSUser>(
        new NullUserStore(), null!, null!, [], [], null!, null!, null!, null!)
    {
        public override Task<FlowOSUser?> GetUserAsync(ClaimsPrincipal principal) => Task.FromResult<FlowOSUser?>(null);
    }

    private sealed class NullUserStore : IUserStore<FlowOSUser>
    {
        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }
}
