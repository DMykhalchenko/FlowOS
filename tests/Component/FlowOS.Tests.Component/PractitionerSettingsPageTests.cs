using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
        // #3887 — SecuritySettingsBody now also injects IStudentClient (to prefill/propagate the shared
        // display name), which every render of this page pulls in regardless of category.
        Services.AddSingleton<FlowOS.Web.Student.IStudentClient>(new FakeStudentClient());
        // Default independent (no active studio collaboration) — most tests here don't care about the
        // #2184 conditional categories; StudioEmployed_HidesPaymentsAndSubscriptionCategories overrides.
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient(isIndependent: true));
        Services.AddSingleton<PractitionerGateState>();
        Services.AddSingleton<ShellGateState>();
        // "security" is the default category — SecuritySettingsBody needs both a UserManager (GetUserAsync
        // short-circuits to null so GetLoginsAsync/the store are never touched) and its own directly-injected
        // AuthenticationStateProvider (separate from the [CascadingParameter] every other page uses).
        Services.AddSingleton<UserManager<FlowOSUser>>(new FakeUserManager());
        Services.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(_authState));
        // #3842 — and a scheme provider: the linked-account rows now ask whether each social provider is
        // configured before offering its link button. No schemes registered is the honest default here.
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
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
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-panel")));
    }

    // #5611 — outside the hard gate, the disciplines category autosaves like every other settings
    // row: no page-level save button, and a toggle commits directly (SetDisciplinesAsync only — no
    // ActivateProfileAsync, no navigation) with a quiet success confirmation.
    [Fact]
    public void DeepLink_ActiveDisciplines_OutsideHardGate_TogglingSavesInline_WithNoSaveRow()
    {
        var practitionerClient = new SpyPractitionerClient();
        Services.RemoveAll<IPractitionerClient>();
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        var nav = Services.GetRequiredService<NavigationManager>();

        var cut = RenderPage(activeQuery: "disciplines");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dms-row")));

        Assert.Empty(cut.FindAll(".settings-save-row"));

        cut.Find(".dms-row input[type=checkbox]").Change(false);

        cut.WaitForAssertion(() => Assert.True(practitionerClient.SetDisciplinesCalled));
        Assert.False(practitionerClient.ActivateProfileCalled);
        Assert.Contains("flow-inline-message-success", cut.Markup);
        // Still on the disciplines category — an inline save never navigates away.
        Assert.Contains("active=disciplines", nav.Uri);
    }

    // #2184 — Платіжна система/Підписка are gated to independent practitioners.
    [Fact]
    public void Independent_ShowsPaymentsAndSubscriptionCategories()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Payments", cut.Markup));
        Assert.Contains("Subscription", cut.Markup);
    }

    [Fact]
    public void StudioEmployed_HidesPaymentsAndSubscriptionCategories()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient(isIndependent: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=tablist]")));
        Assert.DoesNotContain("Payments", cut.Markup);
        Assert.DoesNotContain("Subscription", cut.Markup);
    }

    [Fact]
    public void DisciplinesCategory_BindsErrorAsExpression_NotLiteralString()
    {
        // Regression guard for the literal `Error="_error"` binding bug (would always render the
        // literal text "_error" instead of the field's value) — caught during #1890 review.
        // #5611 — the binding is now conditional on the hard gate (outside it, a rejection surfaces
        // via the row's own flow-inline-message instead of DisciplineMultiSelect's Error prop), so the
        // expression is `@(ShellGate.HardGateActive ? _error : null)` rather than the bare `@_error`.
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "SettingsPage.razor"));
        Assert.DoesNotContain("Error=\"_error\"", markup);
        Assert.Contains("Error=\"@(ShellGate.HardGateActive ? _error : null)\"", markup);
    }

    // #5601 — the disciplines TAB (the ring entry, not the picker's own field label) must say the
    // practitioner picks disciplines to TEACH, not the generic «Дисципліни» every role used to share —
    // see StudentSettingsPageTests' twin asserting the LEARN wording.
    [Fact]
    public void DisciplinesTab_UsesTeachWording_NotTheGenericSharedKey()
    {
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "SettingsPage.razor"));

        Assert.Contains("(\"disciplines\", Localizer[\"Disciplines.SectionDisciplines.Teach\"]),", markup);
    }

    // #3379 — the same query-driven-tab-activation lifecycle bug fixed on Student/SettingsPage.razor:
    // OnInitialized runs exactly once per component instance, but the router reuses this instance
    // across a query-string-only navigation, so resolving `_active` from `?active=` there left a
    // previously-clicked tab stuck active. OnParametersSet runs on every navigation, including the
    // first, so the resolution must live there. See StudentSettingsPageTests for the full rationale and
    // the live-CDP reproduction this guards.
    [Fact]
    public void ActiveTab_IsResolvedFromQueryInOnParametersSet_SoASameInstanceNavigationIsNotStuckOnAStaleTab()
    {
        var markup = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Practitioner", "SettingsPage.razor"));

        var onParametersSetIdx = markup.IndexOf("protected override void OnParametersSet()", StringComparison.Ordinal);
        Assert.True(onParametersSetIdx >= 0,
            "OnParametersSet must exist — it runs on every navigation (including the first), unlike " +
            "OnInitialized which runs only once per component instance.");

        var onInitializedIdx = markup.IndexOf("protected override void OnInitialized()", StringComparison.Ordinal);
        Assert.True(onInitializedIdx >= 0 && onInitializedIdx < onParametersSetIdx);

        var onInitializedBody = markup[onInitializedIdx..onParametersSetIdx];
        Assert.DoesNotContain("RequestedActive", onInitializedBody);

        var onParametersSetBody = markup[onParametersSetIdx..];
        Assert.Contains("RequestedActive", onParametersSetBody[..onParametersSetBody.IndexOf("protected override async Task OnInitializedAsync()", StringComparison.Ordinal)]);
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

    private sealed class FakeStudentClient : FlowOS.Web.Student.IStudentClient
    {
        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto?>(null);

        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Relationships.Application.Queries.StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, FlowOS.Modules.Relationships.Domain.ValueObjects.TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Web.Student.StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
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

    // #5611 — a real taxonomy entry to toggle, and records whether SetDisciplinesAsync/
    // ActivateProfileAsync were called, so the outside-hard-gate autosave test can assert a save
    // happened WITHOUT activating the profile (the hard-gate-only step).
    private sealed class SpyPractitionerClient : IPractitionerClient
    {
        public bool SetDisciplinesCalled { get; private set; }
        public bool ActivateProfileCalled { get; private set; }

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
        {
            ActivateProfileCalled = true;
            throw new NotSupportedException("Outside the hard gate, activation must never be called.");
        }

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
        {
            SetDisciplinesCalled = true;
            return Task.FromResult(new PractitionerProfileDto(
                profileId.Value, Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                disciplines.Select(d => new DisciplineDto(d.Name, d.Category, "wood")).ToList(),
                [], null, null, DateTimeOffset.UtcNow));
        }

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [new("Yoga", "wood")];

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

    // #2184
    private sealed class FakeCollaborationClient(bool isIndependent) : ICollaborationClient
    {
        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(isIndependent);

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();
        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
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
