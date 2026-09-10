using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1895 — errors must never leak a raw exception message, and the two distinct empty-state
// causes (no disciplines configured vs. zero matches) must read differently (page-canon §8).
public sealed class FindSpacePageTests : FlowOSTestContext
{
    public FindSpacePageTests()
    {
        Services.AddSingleton<IDisciplineTaxonomyReader>(new NullTaxonomyReader());
    }

    [Fact]
    public void SearchFailure_ShowsFriendlyMessage_NotRawExceptionText()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        var discoverClient = new FakeDiscoverClient
        {
            Throws = new InvalidOperationException("space.search_unavailable"),
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(discoverClient);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-error")));
        Assert.DoesNotContain("space.search_unavailable", cut.Markup);
    }

    [Fact]
    public void NoDisciplinesConfigured_ShowsSetDisciplinesMessage()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [], [], null, null, DateTimeOffset.UtcNow),
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Set your disciplines", cut.Markup));
        Assert.DoesNotContain("Try adjusting them", cut.Markup);
    }

    [Fact]
    public void DisciplinesConfigured_ZeroMatches_ShowsDistinctMessage()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [] });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Try adjusting them", cut.Markup));
        Assert.DoesNotContain("Set your disciplines", cut.Markup);
    }

    // #3611 — .disc-tag rendered with no backing CSS anywhere in the shipped app, so every element
    // tag looked identical. A class-name-present assertion would have shipped this bug too — it must
    // be the resolved COLOUR that differs between elements.
    [Fact]
    public void DisciplineTags_ResolveToDistinctColoursPerElement()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        var discoverClient = new FakeDiscoverClient
        {
            Results =
            [
                new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga", "Boxing"]),
            ],
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(discoverClient);
        Services.AddSingleton<IDisciplineTaxonomyReader>(new PerDisciplineTaxonomyReader());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("disc-tag--wood", cut.Markup));
        Assert.Contains("disc-tag--fire", cut.Markup);

        var css = ReadFindSpacePageCss();
        var woodColour = ResolveDiscTagColour(css, "wood");
        var fireColour = ResolveDiscTagColour(css, "fire");

        Assert.NotNull(woodColour);
        Assert.NotNull(fireColour);
        Assert.NotEqual(woodColour, fireColour);
    }

    // #4785 — the tile's request action must call InviteCollaborationCommand with the VIEWING
    // practitioner's own actor/profile id and the tile's tenant id (practitioner-initiated), reusing
    // the same command a host uses to invite (PractitionerDetail.InviteAsync) with the roles reversed.
    [Fact]
    public void RequestCollaboration_CallsInviteWithOwnActorAndTileTenant()
    {
        var actorId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                profileId, actorId, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        var discoverClient = new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])],
        };
        var collaborationClient = new CapturingCollaborationClient();
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(discoverClient);
        Services.AddSingleton<ICollaborationClient>(collaborationClient);

        var cut = RenderPage(actorId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile-action")));

        cut.Find(".fsp-tile-action").Click();

        cut.WaitForAssertion(() => Assert.True(collaborationClient.Invited));
        Assert.Equal(tenantId, collaborationClient.CapturedTenantId);
        Assert.Equal(actorId, collaborationClient.CapturedActorId);
        Assert.Equal(profileId, collaborationClient.CapturedProfileId);
        cut.WaitForAssertion(() => Assert.Contains("Collaboration requested", cut.Markup));
    }

    // #4785 — the shared practitioner.collaboration_already_exists guard must be shown, not swallowed,
    // same rule PractitionerDetail.InviteAsync already follows for the host-initiated direction.
    [Fact]
    public void RequestCollaboration_DuplicateGuard_ShowsRefusalMessage()
    {
        var practitionerClient = new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
        };
        var discoverClient = new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga"])],
        };
        Services.AddSingleton<IPractitionerClient>(practitionerClient);
        Services.AddSingleton<IDiscoverClient>(discoverClient);
        Services.AddSingleton<ICollaborationClient>(
            new CapturingCollaborationClient { Throws = new InvalidOperationException("practitioner.collaboration_already_exists") });

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile-action")));

        cut.Find(".fsp-tile-action").Click();

        cut.WaitForAssertion(() => Assert.Contains("practitioner.collaboration_already_exists", cut.Markup));
        Assert.DoesNotContain("Collaboration requested", cut.Markup);
    }

    // #4780 — every string on this page was hardcoded English, with zero @Localizer usage: the page
    // rendered identically regardless of the active locale. A markup-only assertion under the default
    // (English) test culture would not have caught that regression; this pins the Ukrainian text
    // actually appearing under a Ukrainian UI culture, and the English literal NOT appearing.
    [Fact]
    public void UnderUkrainianCulture_RendersUkrainianCopy_NotTheHardcodedEnglish()
    {
        InCulture("uk", () =>
        {
            var practitionerClient = new FakePractitionerClient
            {
                Profile = new PractitionerProfileDto(
                    Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                    [], [], null, null, DateTimeOffset.UtcNow),
            };
            Services.AddSingleton<IPractitionerClient>(practitionerClient);
            Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient());

            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Contains("Знайти студію", cut.Markup));
            Assert.Contains("Студії, де вітають ваші дисципліни", cut.Markup);
            Assert.Contains("Вкажіть свої дисципліни", cut.Markup);
            Assert.DoesNotContain("Find your studio", cut.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Set your disciplines", cut.Markup, StringComparison.Ordinal);
        });
    }

    private static void InCulture(string culture, Action body)
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            body();
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    private static string ReadFindSpacePageCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages",
            "Practitioner", "FindSpacePage.razor.css");
        Assert.True(File.Exists(path), $"FindSpacePage.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string? ResolveDiscTagColour(string css, string element)
    {
        var match = Regex.Match(css, $@"\.disc-tag--{element}\s*\{{[^}}]*color:\s*var\(--[a-z0-9-]+-ink,\s*(#[0-9a-fA-F]{{3,8}})\)");
        return match.Success ? match.Groups[1].Value : null;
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

    private sealed class PerDisciplineTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = disciplineName switch
            {
                "Boxing" => "fire",
                _ => "wood",
            };
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid? actorId = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, (actorId ?? Guid.NewGuid()).ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FindSpacePage>());
    }

    private sealed class NullTaxonomyReader : IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "wood";
            return true;
        }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetAll() => [];
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public PractitionerProfileDto? Profile { get; set; }

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Profile);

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
            => throw new NotSupportedException();
    }

    private sealed class FakeDiscoverClient : IDiscoverClient
    {
        public IReadOnlyList<SpaceSearchResultDto> Results { get; set; } = [];
        public Exception? Throws { get; set; }

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
            IReadOnlyList<string>? disciplineNames, CancellationToken ct)
            => Throws is not null ? throw Throws : Task.FromResult(Results);
    }

    private sealed class CapturingCollaborationClient : ICollaborationClient
    {
        public bool Invited { get; private set; }
        public Guid CapturedTenantId { get; private set; }
        public Guid CapturedActorId { get; private set; }
        public Guid CapturedProfileId { get; private set; }
        public Exception? Throws { get; set; }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(true);

        public Task<CollaborationDto> InviteAsync(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, PlatformActorId actorId,
            PractitionerProfileId profileId, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
        {
            if (Throws is not null) throw Throws;

            Invited = true;
            CapturedTenantId = tenantId.Value;
            CapturedActorId = actorId.Value;
            CapturedProfileId = profileId.Value;
            return Task.FromResult(new CollaborationDto(
                Guid.NewGuid(), tenantId.Value, actorId.Value, profileId.Value, "Invited", false));
        }

        public Task<CollaborationDto> AcceptAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty acceptedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> DeclineAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty declinedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> WithdrawAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty withdrawnBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> PauseAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty pausedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> ResumeAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty resumedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<CollaborationDto> EndAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, string reasonCode, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty endedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<CollaborationDto> GrantPorukaAsync(FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId id, bool isEmergingTalent, FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
