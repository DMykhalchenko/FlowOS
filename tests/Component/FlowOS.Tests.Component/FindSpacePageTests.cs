using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Relationships;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using CollaborationId = FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationId;
using CollaborationParty = FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationParty;
using CollaborationPartyRole = FlowOS.Modules.Practitioner.Domain.Collaborations.CollaborationPartyRole;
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

    // #5609 — the propose action lives on the contextual nav-dock, not on the tile: selecting a tile
    // morphs ShellDockState the same way EventDetail/HostLeaseDetail do (owner ruling, 2026-09-14).
    [Fact]
    public void SelectingATile_MorphsDockToProposeKey()
    {
        var tenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])],
        });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile")));

        cut.Find(".fsp-tile").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var keys = dock.Current!.Keys!;
        var action = Assert.Single(keys, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("Request collaboration", action.Label);
        Assert.True(action.Enabled);
    }

    // #4785/#5609 — the dock key must call InviteCollaborationCommand with the VIEWING practitioner's
    // own actor/profile id and the tile's tenant id (practitioner-initiated), reusing the same command
    // a host uses to invite (PractitionerDetail.InviteAsync) with the roles reversed. On success the
    // tile switches to the persisted "sent" state carrying the date (#5609).
    [Fact]
    public async Task ProposeKey_CallsInviteWithOwnActorAndTileTenant_AndTileShowsSentState()
    {
        var actorId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId, profileId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])],
        });
        var collaborationClient = new CapturingCollaborationClient();
        Services.AddSingleton<ICollaborationClient>(collaborationClient);

        var cut = RenderPage(actorId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile")));
        cut.Find(".fsp-tile").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(collaborationClient.Invited);
        Assert.Equal(tenantId, collaborationClient.CapturedTenantId);
        Assert.Equal(actorId, collaborationClient.CapturedActorId);
        Assert.Equal(profileId, collaborationClient.CapturedProfileId);
        cut.WaitForAssertion(() => Assert.Contains("Requested", cut.Markup));
    }

    // #4785 — the shared practitioner.collaboration_already_exists guard must be shown, not swallowed,
    // same rule PractitionerDetail.InviteAsync already follows for the host-initiated direction.
    [Fact]
    public async Task ProposeKey_DuplicateGuard_ShowsRefusalMessage()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga"])],
        });
        Services.AddSingleton<ICollaborationClient>(
            new CapturingCollaborationClient { Throws = new InvalidOperationException("practitioner.collaboration_already_exists") });

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile")));
        cut.Find(".fsp-tile").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("practitioner.collaboration_already_exists", cut.Markup));
        Assert.DoesNotContain("Requested", cut.Markup);
    }

    // #5609 — a request already sent must survive a reload: seeded from GetOwnCollaborationsAsync
    // (Invited + InitiatedBy=Practitioner), not from in-memory-only page state, and the tile then
    // offers Withdraw instead of Propose on select.
    [Fact]
    public void ExistingOwnRequest_SeedsSentState_AndOffersWithdrawOnSelect()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var collaborationId = Guid.NewGuid();
        var invitedAt = DateTimeOffset.UtcNow.AddDays(-1);
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])],
        });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient
        {
            OwnCollaborations =
            [
                new CollaborationDto(collaborationId, tenantId, actorId, Guid.NewGuid(), "Invited", false,
                    InitiatedBy: CollaborationPartyRole.Practitioner, InvitedAt: invitedAt),
            ],
        });

        var cut = RenderPage(actorId);
        cut.WaitForAssertion(() => Assert.Contains("Requested", cut.Markup));

        cut.Find(".fsp-tile").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var action = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        Assert.Equal("Withdraw proposal", action.Label);
    }

    // #5609 — withdraw is the initiator's OWN transition (StudioCollaboration.Withdraw); the dock key
    // must call WithdrawAsync with the collaboration id the sent state was seeded from.
    [Fact]
    public async Task WithdrawKey_CallsWithdraw_AndClearsSentState()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var collaborationId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])],
        });
        var collaborationClient = new CapturingCollaborationClient
        {
            OwnCollaborations =
            [
                new CollaborationDto(collaborationId, tenantId, actorId, Guid.NewGuid(), "Invited", false,
                    InitiatedBy: CollaborationPartyRole.Practitioner, InvitedAt: DateTimeOffset.UtcNow),
            ],
        };
        Services.AddSingleton<ICollaborationClient>(collaborationClient);

        var cut = RenderPage(actorId);
        cut.WaitForAssertion(() => Assert.Contains("Requested", cut.Markup));
        cut.Find(".fsp-tile").Click();

        var dock = Services.GetRequiredService<ShellDockState>();
        var key = Assert.Single(dock.Current!.Keys!, k => k.Kind == DockKeyKind.Primary);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());

        Assert.True(collaborationClient.Withdrawn);
        Assert.Equal(collaborationId, collaborationClient.CapturedWithdrawId);
        cut.WaitForAssertion(() => Assert.DoesNotContain("Requested", cut.Markup));
    }

    // #5744 — a practitioner who also hosts a studio must not see that studio as a space to
    // collaborate with: the domain refuses the request anyway, but offering a tile that always errors
    // is a dead end. Two spaces come back, one of them the viewer's own tenant; only the other renders.
    [Fact]
    public void OwnHostedStudio_IsExcludedFromResults()
    {
        var actorId = Guid.NewGuid();
        var ownTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results =
            [
                new SpaceSearchResultDto(ownTenantId, "My Own Studio", "own-studio", ["Yoga"]),
                new SpaceSearchResultDto(otherTenantId, "Another Studio", "another-studio", ["Yoga"]),
            ],
        });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage(actorId, hostOfTenantId: ownTenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile")));
        Assert.DoesNotContain("My Own Studio", cut.Markup);
        Assert.Contains("Another Studio", cut.Markup);
    }

    // The mirror case: a studio a practitioner hosts does not hide EVERY tile, only its own — and a
    // practitioner who hosts no studio at all (the ordinary case) is unaffected by the filter.
    [Fact]
    public void HostingADifferentStudio_DoesNotExcludeIt()
    {
        var actorId = Guid.NewGuid();
        var ownTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(otherTenantId, "Another Studio", "another-studio", ["Yoga"])],
        });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage(actorId, hostOfTenantId: ownTenantId);

        cut.WaitForAssertion(() => Assert.Contains("Another Studio", cut.Markup));
    }

    // #5609 — item 1: a tile opens the studio's public page, independent of selecting it for the
    // propose/withdraw dock action.
    [Fact]
    public void Tile_LinksToStudioPublicPage()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "my-studio-slug", ["Yoga"])],
        });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("/s/my-studio-slug", cut.Find(".fsp-tile-name").GetAttribute("href")));
    }

    // #6780 — direction A, the practitioner is told (canon: find-space spec → «Рекомендована студія»). The recommended
    // studio is first, already selected, carries the recommender's line, and the dock gains «Відхилити».
    private sealed class RecordingRecommendationClient(RecipientRecommendation? found, Exception? refuseDismiss = null)
        : ICollaborationRecommendationClient
    {
        public List<CollaborationRecommendationId> Dismissed { get; } = [];

        public Task<RecommendationViewerState> GetViewerStateAsync(
            PlatformActorId viewer, PlatformActorId practitioner, CancellationToken cancellationToken)
            => Task.FromResult(RecommendationViewerState.Empty);

        public Task RecommendAsync(
            PlatformActorId recommender, RecommendationDirection direction, PlatformActorId practitioner,
            TenantId studio, string? note, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<RecipientRecommendation?> GetForRecipientAsync(
            CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
            => Task.FromResult(found);

        public Task DismissAsync(
            CollaborationRecommendationId recommendationId, PlatformActorId viewer, CancellationToken cancellationToken)
        {
            if (refuseDismiss is not null)
                return Task.FromException(refuseDismiss);
            Dismissed.Add(recommendationId);
            return Task.CompletedTask;
        }
    }

    private static RecipientRecommendation ARecommendedStudio(Guid studioId, string name = "Тиша") => new(
        CollaborationRecommendationId.New(), RecommendationDirection.StudioToPractitioner, studioId, name, "Анна",
        "Вам би тут сподобалось", new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero), Guid.NewGuid());

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderRecommended(
        RecordingRecommendationClient recommendations, IReadOnlyList<SpaceSearchResultDto> search)
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = search });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());
        Services.AddScoped<ICollaborationRecommendationClient>(_ => recommendations);
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/find-space?recommendation={Guid.NewGuid()}");
        return RenderPage();
    }

    [Fact]
    public void ARecommendedStudio_ThatIsNotASearchResult_IsPinnedFirst_Selected_WithTheRecommendersLine()
    {
        var recommended = Guid.NewGuid();
        var cut = RenderRecommended(
            new RecordingRecommendationClient(ARecommendedStudio(recommended)),
            [new SpaceSearchResultDto(Guid.NewGuid(), "Інша студія", "inshа", ["Yoga"])]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fsp-tile").Count));
        var first = cut.FindAll(".fsp-tile")[0];
        Assert.Contains("Тиша", first.TextContent);
        Assert.Contains("fsp-tile--selected", first.ClassName);
        Assert.Equal("Анна recommends this studio", first.QuerySelector(".fsp-rec-from")!.TextContent.Trim());
        Assert.Equal("Вам би тут сподобалось", first.QuerySelector(".fsp-rec-note")!.TextContent);
        Assert.DoesNotContain("fsp-tile--selected", cut.FindAll(".fsp-tile")[1].ClassName);
    }

    [Fact]
    public void ARecommendedStudio_ThatIsAlsoASearchResult_IsMovedFirst_NotShownTwice()
    {
        var recommended = Guid.NewGuid();
        var cut = RenderRecommended(
            new RecordingRecommendationClient(ARecommendedStudio(recommended)),
            [
                new SpaceSearchResultDto(Guid.NewGuid(), "Інша студія", "inshа", ["Yoga"]),
                new SpaceSearchResultDto(recommended, "Тиша", "tysha", ["Yoga"]),
            ]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fsp-tile").Count));
        Assert.Contains("Тиша", cut.FindAll(".fsp-tile")[0].TextContent);
        Assert.Single(cut.FindAll(".fsp-rec-from"));
    }

    [Fact]
    public void WithTheRecommendationSelected_TheDockOffersRequestAndAnUndangerousDismiss()
    {
        var cut = RenderRecommended(
            new RecordingRecommendationClient(ARecommendedStudio(Guid.NewGuid())), []);

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var keys = dock.Current!.Keys!;
        Assert.Single(keys, k => k.Label == "Request collaboration");
        var dismiss = Assert.Single(keys, k => k.Label == "Dismiss");
        Assert.Equal(DockKeyKind.Default, dismiss.Kind);
    }

    [Fact]
    public async Task Dismiss_RemovesThePinnedTile_TheLine_AndTheKey_AndSaysSo()
    {
        var recommended = Guid.NewGuid();
        var recommendations = new RecordingRecommendationClient(ARecommendedStudio(recommended));
        var cut = RenderRecommended(recommendations, [new SpaceSearchResultDto(Guid.NewGuid(), "Інша студія", "inshа", ["Yoga"])]);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(dock.Current!.Keys!, k => k.Label == "Dismiss"));

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Dismiss").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Single(recommendations.Dismissed));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile")));
        Assert.Empty(cut.FindAll(".fsp-rec-from"));
        Assert.DoesNotContain("Тиша", cut.Markup);
        Assert.Equal("Recommendation dismissed.", cut.Find("[role=status]").TextContent);
        Assert.Null(dock.Current);
    }

    [Fact]
    public async Task Dismiss_OfAStudioThatIsAlsoASearchResult_KeepsItAsAnOrdinaryTile()
    {
        var recommended = Guid.NewGuid();
        var recommendations = new RecordingRecommendationClient(ARecommendedStudio(recommended));
        var cut = RenderRecommended(recommendations, [new SpaceSearchResultDto(recommended, "Тиша", "tysha", ["Yoga"])]);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Single(dock.Current!.Keys!, k => k.Label == "Dismiss"));

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.Label == "Dismiss").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsp-rec-from")));
        Assert.Single(cut.FindAll(".fsp-tile"));
        Assert.DoesNotContain(dock.Current?.Keys ?? [], k => k.Label == "Dismiss");
    }

    [Fact]
    public void ARecommendationThatIsNotTheViewers_IsThePlainPage_NoPinNoLineNoDismiss()
    {
        var cut = RenderRecommended(
            new RecordingRecommendationClient(found: null),
            [new SpaceSearchResultDto(Guid.NewGuid(), "Інша студія", "inshа", ["Yoga"])]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile")));
        Assert.Empty(cut.FindAll(".fsp-rec-from"));
        Assert.DoesNotContain("fsp-tile--selected", cut.Find(".fsp-tile").ClassName);
        Assert.Null(Services.GetRequiredService<ShellDockState>().Current);
    }

    [Fact]
    public void ARecommendedStudio_IsPinnedEvenWhenThePractitionerHasNoDisciplinesYet()
    {
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [], [], null, null, DateTimeOffset.UtcNow),
        });
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient());
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());
        Services.AddScoped<ICollaborationRecommendationClient>(
            _ => new RecordingRecommendationClient(ARecommendedStudio(Guid.NewGuid())));
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/practitioner/find-space?recommendation={Guid.NewGuid()}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-tile")));
        Assert.Contains("Тиша", cut.Find(".fsp-tile").TextContent);
    }

    private static FakePractitionerClient PractitionerClientWithYoga(Guid? actorId = null, Guid? profileId = null) => new()
    {
        Profile = new PractitionerProfileDto(
            profileId ?? Guid.NewGuid(), actorId ?? Guid.NewGuid(), "Practitioner", "practitioner", "Active",
            [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
    };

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

            cut.WaitForAssertion(() => Assert.Contains("Знайти простір", cut.Markup));
            Assert.Contains("Де приймають викладачів вашого напряму", cut.Markup);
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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(
        Guid? actorId = null, Guid? hostOfTenantId = null)
    {
        List<Claim> claims =
        [
            new Claim(FlowClaimTypes.PlatformActorId, (actorId ?? Guid.NewGuid()).ToString()),
        ];
        if (hostOfTenantId is { } tenantId)
        {
            claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Host));
            claims.Add(new Claim(FlowClaimTypes.TenantIdSnakeCase, tenantId.ToString()));
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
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
        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeDiscoverClient : IDiscoverClient
    {
        public IReadOnlyList<SpaceSearchResultDto> Results { get; set; } = [];
        public Exception? Throws { get; set; }

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, string? nameContains, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
            IReadOnlyList<string>? disciplineNames, CancellationToken ct)
            => Throws is not null ? throw Throws : Task.FromResult(Results);

        public Task<int> CountPractitionersAsync(string? locality, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class CapturingCollaborationClient : ICollaborationClient
    {
        public bool Invited { get; private set; }
        public bool Withdrawn { get; private set; }
        public Guid CapturedTenantId { get; private set; }
        public Guid CapturedActorId { get; private set; }
        public Guid CapturedProfileId { get; private set; }
        public Guid CapturedWithdrawId { get; private set; }
        public Exception? Throws { get; set; }
        public IReadOnlyList<CollaborationDto> OwnCollaborations { get; set; } = [];

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(OwnCollaborations);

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

        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken)
        {
            if (Throws is not null) throw Throws;

            Withdrawn = true;
            CapturedWithdrawId = id.Value;
            return Task.FromResult(new CollaborationDto(id.Value, Guid.Empty, Guid.Empty, Guid.Empty, "Withdrawn", false));
        }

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
