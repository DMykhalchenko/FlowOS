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
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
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

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fer")));
        Assert.DoesNotContain("space.search_unavailable", cut.Markup);
    }

    // #10732 (audit class К5) — a failed search is an error with a retry, not a bare paragraph; any exception counts, not only a domain one; the retry shows the spaces once the read works.
    [Fact]
    public void SearchFailure_HasARetry_ThenTheRetryShowsTheSpaces()
    {
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient
        {
            Profile = new PractitionerProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, new DateTimeOffset(2026, 11, 18, 0, 0, 0, TimeSpan.Zero)),
        });
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Sakura Studio", "sakura", ["Yoga"])],
            FailingReads = 1,
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer button")));
        Assert.DoesNotContain("Sakura Studio", cut.Markup);

        cut.Find(".fer button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Sakura Studio", cut.Markup));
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

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("a[name=find-space-set-disciplines]")));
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
        Assert.Empty(cut.FindAll("a[name=find-space-set-disciplines]"));
    }

    // Board FindSpace: «Простори 2», a row = initials circle · name · the disciplines the space waits for; the pill «Запропонувати» proposes.
    [Fact]
    public void Spaces_AreFlatRowsWithACount_AndTheDisciplinesTheySpeakOf()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results =
            [
                new SpaceSearchResultDto(Guid.NewGuid(), "Студія «Ясень»", "yasen", ["Yoga", "Boxing"]),
                new SpaceSearchResultDto(Guid.NewGuid(), "Обрій", "obrii", ["Yoga"]),
            ],
        });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fsp-row").Count));
        Assert.Contains("2", cut.Find(".fsp-eyebrow").TextContent);
        // #13433 — boards FindSpace / DeskFindSpace draw a kicker above the title.
        Assert.NotEmpty(cut.Find(".fsp-kicker").TextContent.Trim());
        Assert.Equal("СЯ", cut.FindAll(".fsp-avatar")[0].TextContent);
        Assert.Contains("Yoga", cut.FindAll(".fsp-caption")[0].TextContent);
        Assert.Equal(2, cut.FindAll("button[name=find-space-propose]").Count);
    }

    // The pill sends at once and the toast «Запит надіслано · Скасувати» holds the command (D52-R11): the row reads «запит надіслано» and the client has not been called yet.
    [Fact]
    public void ProposePill_MarksTheRowSentAtOnce_AndHoldsTheCommandBehindTheToast()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga"])] });
        var client = new CapturingCollaborationClient();
        Services.AddSingleton<ICollaborationClient>(client);
        var notices = Services.GetRequiredService<ShellNotices>();

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button[name=find-space-propose]").Click());

        cut.WaitForAssertion(() => Assert.Contains("request sent", cut.Find(".fsp-state").TextContent));
        Assert.Empty(cut.FindAll("button[name=find-space-propose]"));
        Assert.NotNull(notices.Toast);
        Assert.False(client.Invited);
    }

    // #4785/#5609 — when the toast ends the command goes with the VIEWING practitioner's own actor/profile and the row's tenant (practitioner-initiated).
    [Fact]
    public void WhenTheToastEnds_InviteGoesWithOwnActorProfileAndTheRowsTenant()
    {
        var actorId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId, profileId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])] });
        var client = new CapturingCollaborationClient();
        Services.AddSingleton<ICollaborationClient>(client);
        var notices = Services.GetRequiredService<ShellNotices>();

        var cut = RenderPage(actorId);
        cut.WaitForAssertion(() => cut.Find("button[name=find-space-propose]").Click());
        cut.WaitForAssertion(() => Assert.NotNull(notices.Toast));

        notices.DismissToast();

        Assert.True(SpinWait.SpinUntil(() => client.Invited, TimeSpan.FromSeconds(5)));
        Assert.Equal(tenantId, client.CapturedTenantId);
        Assert.Equal(actorId, client.CapturedActorId);
        Assert.Equal(profileId, client.CapturedProfileId);
    }

    // «Скасувати» is the one way the command does not go: the row is a proposable row again and the client was never called.
    [Fact]
    public async Task Undo_RestoresTheRow_AndNothingWasSent()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga"])] });
        var client = new CapturingCollaborationClient();
        Services.AddSingleton<ICollaborationClient>(client);
        var notices = Services.GetRequiredService<ShellNotices>();

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button[name=find-space-propose]").Click());
        cut.WaitForAssertion(() => Assert.NotNull(notices.Toast));

        var toast = notices.Toast!;
        notices.DismissToast(toast, commit: false);
        await toast.Undo!();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name=find-space-propose]")));
        Assert.False(client.Invited);
    }

    // #4785 — the shared practitioner.collaboration_already_exists guard is shown, not swallowed, and the row goes back to proposable.
    [Fact]
    public void WhenTheInviteIsRefused_TheRefusalIsShown_AndTheRowIsProposableAgain()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga"])] });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient { Throws = new InvalidOperationException("practitioner.collaboration_already_exists") });
        var notices = Services.GetRequiredService<ShellNotices>();

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button[name=find-space-propose]").Click());
        cut.WaitForAssertion(() => Assert.NotNull(notices.Toast));
        notices.DismissToast();

        cut.WaitForAssertion(() => Assert.Contains(FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.Localize("practitioner.collaboration_already_exists"), cut.Find("[role=alert]").TextContent));
        Assert.Single(cut.FindAll("button[name=find-space-propose]"));
    }

    // Board FindSpaceSheet: a row opens the sheet; the keys are «Сторінка» and the main key without a label.
    [Fact]
    public void RowOpensASheet_WhoseKeysArePageAndTheMainKey()
    {
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga());
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Studio", "studio", ["Yoga"])] });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=find-space-row]").Click());

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")).ToList();
            Assert.Equal(["Page", "Propose a collaboration"], labels);
        });
        Assert.Equal(["Propose"], cut.Find(".fpa-key.ar-key--main").QuerySelectorAll(".ar-label").Select(l => l.TextContent.Trim()));
    }

    // #5609 — a request already sent survives a reload: seeded from GetOwnCollaborationsAsync (Invited + InitiatedBy=Practitioner); the sheet then offers «Відкликати» (board FindSpaceSentSheet).
    [Fact]
    public void ExistingOwnRequest_ReadsSent_AndTheSheetOffersWithdraw()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])] });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient
        {
            OwnCollaborations =
            [
                new CollaborationDto(Guid.NewGuid(), tenantId, actorId, Guid.NewGuid(), "Invited", false,
                    InitiatedBy: CollaborationPartyRole.Practitioner, InvitedAt: DateTimeOffset.UtcNow.AddDays(-1)),
            ],
        });

        var cut = RenderPage(actorId);
        cut.WaitForAssertion(() => Assert.Contains("request sent", cut.Find(".fsp-state").TextContent));
        cut.Find("[data-testid=find-space-row]").Click();

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")).ToList();
            Assert.Equal(["Page", "Withdraw"], labels);
        });
    }

    // #5609 — the withdraw key calls WithdrawAsync with the collaboration id the sent state was seeded from.
    [Fact]
    public void WithdrawKey_CallsWithdraw_AndTheRowIsProposableAgain()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var collaborationId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(tenantId, "Studio", "studio", ["Yoga"])] });
        var client = new CapturingCollaborationClient
        {
            OwnCollaborations =
            [
                new CollaborationDto(collaborationId, tenantId, actorId, Guid.NewGuid(), "Invited", false,
                    InitiatedBy: CollaborationPartyRole.Practitioner, InvitedAt: DateTimeOffset.UtcNow),
            ],
        };
        Services.AddSingleton<ICollaborationClient>(client);

        var cut = RenderPage(actorId);
        cut.WaitForAssertion(() => cut.Find("[data-testid=find-space-row]").Click());
        cut.WaitForAssertion(() => cut.Find(".fpa-key[aria-label=Withdraw]").Click());

        cut.WaitForAssertion(() => Assert.True(client.Withdrawn));
        Assert.Equal(collaborationId, client.CapturedWithdrawId);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name=find-space-propose]")));
    }

    // A space that has invited this teacher says «запрошення» and leads to the answer; it offers no pill.
    [Fact]
    public void ASpaceThatInvitedTheTeacher_SaysSo_AndOffersNoPill()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(tenantId, "Ясень", "yasen", ["Yoga"])] });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient
        {
            OwnCollaborations =
            [
                new CollaborationDto(Guid.NewGuid(), tenantId, actorId, Guid.NewGuid(), "Invited", false,
                    InitiatedBy: CollaborationPartyRole.Studio, InvitedAt: DateTimeOffset.UtcNow),
            ],
        });

        var cut = RenderPage(actorId);

        cut.WaitForAssertion(() => Assert.Equal("/practitioner/collaborations", cut.Find("a.fsp-state").GetAttribute("href")));
        Assert.Empty(cut.FindAll("button[name=find-space-propose]"));
    }

    // #5744 — a practitioner who also hosts a studio does not see that studio as a space to collaborate with.
    [Fact]
    public void OwnHostedStudio_IsExcludedFromResults()
    {
        var actorId = Guid.NewGuid();
        var ownTenantId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient
        {
            Results =
            [
                new SpaceSearchResultDto(ownTenantId, "My Own Studio", "own-studio", ["Yoga"]),
                new SpaceSearchResultDto(Guid.NewGuid(), "Another Studio", "another-studio", ["Yoga"]),
            ],
        });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage(actorId, hostOfTenantId: ownTenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-row")));
        Assert.DoesNotContain("My Own Studio", cut.Markup);
        Assert.Contains("Another Studio", cut.Markup);
    }

    [Fact]
    public void HostingADifferentStudio_DoesNotExcludeIt()
    {
        var actorId = Guid.NewGuid();
        Services.AddSingleton<IPractitionerClient>(PractitionerClientWithYoga(actorId));
        Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient { Results = [new SpaceSearchResultDto(Guid.NewGuid(), "Another Studio", "another-studio", ["Yoga"])] });
        Services.AddSingleton<ICollaborationClient>(new CapturingCollaborationClient());

        var cut = RenderPage(actorId, hostOfTenantId: Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Another Studio", cut.Markup));
    }

    // #6780 — the recommended studio is pinned FIRST under «Рекомендація», carries the recommender's line, and its sheet arrives open with «Відхилити».
    [Fact]
    public void ARecommendedStudio_ThatIsNotASearchResult_IsPinnedFirst_UnderItsOwnGroup_WithItsSheetOpen()
    {
        var cut = RenderRecommended(
            new RecordingRecommendationClient(ARecommendedStudio(Guid.NewGuid())),
            [new SpaceSearchResultDto(Guid.NewGuid(), "Інша студія", "inshа", ["Yoga"])]);

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fsp-group").Count));
        var groups = cut.FindAll(".fsp-group");
        Assert.Contains("Тиша", groups[0].TextContent);
        Assert.Equal("Анна recommends this studio", groups[0].QuerySelector(".fsp-caption")!.TextContent.Trim());
        Assert.Contains("Інша студія", groups[1].TextContent);
        Assert.Contains("Dismiss", cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")));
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

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".fsp-row").Count));
        Assert.Contains("Тиша", cut.FindAll(".fsp-row")[0].TextContent);
        Assert.Equal(1, cut.FindAll(".fsp-row").Count(r => r.TextContent.Contains("Тиша")));
    }

    [Fact]
    public void TheRecommendationSheet_OffersProposeAndAnUndangerousDismiss()
    {
        var cut = RenderRecommended(new RecordingRecommendationClient(ARecommendedStudio(Guid.NewGuid())), []);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fpa-key[aria-label=Dismiss]")));
        Assert.Single(cut.FindAll(".fpa-key[aria-label='Propose a collaboration']"));
        Assert.DoesNotContain("ar-key--danger", cut.Find(".fpa-key[aria-label=Dismiss]").ClassName);
    }

    [Fact]
    public void Dismiss_RemovesThePinnedRow_TheGroup_AndSaysSo()
    {
        var recommendations = new RecordingRecommendationClient(ARecommendedStudio(Guid.NewGuid()));
        var cut = RenderRecommended(recommendations, [new SpaceSearchResultDto(Guid.NewGuid(), "Інша студія", "inshа", ["Yoga"])]);
        cut.WaitForAssertion(() => cut.Find(".fpa-key[aria-label=Dismiss]").Click());

        cut.WaitForAssertion(() => Assert.Single(recommendations.Dismissed));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-row")));
        Assert.DoesNotContain("Тиша", cut.Markup);
        Assert.Equal("Recommendation dismissed.", cut.Find("[role=status]").TextContent);
    }

    [Fact]
    public void Dismiss_OfAStudioThatIsAlsoASearchResult_KeepsItAsAnOrdinaryRow()
    {
        var recommended = Guid.NewGuid();
        var recommendations = new RecordingRecommendationClient(ARecommendedStudio(recommended));
        var cut = RenderRecommended(recommendations, [new SpaceSearchResultDto(recommended, "Тиша", "tysha", ["Yoga"])]);
        cut.WaitForAssertion(() => cut.Find(".fpa-key[aria-label=Dismiss]").Click());

        cut.WaitForAssertion(() => Assert.Single(recommendations.Dismissed));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-row")));
        Assert.Contains("Тиша", cut.Markup);
    }

    [Fact]
    public void ARecommendationThatIsNotTheViewers_IsThePlainPage_NoPinNoDismiss()
    {
        var cut = RenderRecommended(
            new RecordingRecommendationClient(found: null),
            [new SpaceSearchResultDto(Guid.NewGuid(), "Інша студія", "inshа", ["Yoga"])]);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-row")));
        Assert.Single(cut.FindAll(".fsp-group"));
        Assert.Empty(cut.FindAll(".fss-sheet"));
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

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fsp-row")));
        Assert.Contains("Тиша", cut.Find(".fsp-row").TextContent);
    }

    // #4780 — every string on this page was hardcoded English; pin the Ukrainian text under a Ukrainian UI culture (board FindSpaceEmpty).
    [Fact]
    public void UnderUkrainianCulture_RendersUkrainianCopy_NotTheHardcodedEnglish()
    {
        InCulture("uk", () =>
        {
            Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient
            {
                Profile = new PractitionerProfileDto(
                    Guid.NewGuid(), Guid.NewGuid(), "Practitioner", "practitioner", "Active",
                    [], [], null, null, DateTimeOffset.UtcNow),
            });
            Services.AddSingleton<IDiscoverClient>(new FakeDiscoverClient());

            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Contains("Знайти простір", cut.Markup));
            Assert.Contains("Вкажіть свої напрями, і ми покажемо простори", cut.Markup);
            Assert.Contains("Вказати мої напрями", cut.Markup);
            Assert.DoesNotContain("Find a space", cut.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Add my disciplines", cut.Markup, StringComparison.Ordinal);
        });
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
    private static FakePractitionerClient PractitionerClientWithYoga(Guid? actorId = null, Guid? profileId = null) => new()
    {
        Profile = new PractitionerProfileDto(
            profileId ?? Guid.NewGuid(), actorId ?? Guid.NewGuid(), "Practitioner", "practitioner", "Active",
            [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow),
    };

    // #4780 — every string on this page was hardcoded English, with zero @Localizer usage: the page
    // rendered identically regardless of the active locale. A markup-only assertion under the default
    // (English) test culture would not have caught that regression; this pins the Ukrainian text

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

        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeDiscoverClient : IDiscoverClient
    {
        public IReadOnlyList<SpaceSearchResultDto> Results { get; set; } = [];
        public Exception? Throws { get; set; }

        // #10732 — the first N searches fail with a plain exception, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<IReadOnlyList<PractitionerSearchResultReadModel>> SearchPractitionersAsync(
            IReadOnlyList<string>? elements, IReadOnlyList<string>? disciplines, string? locality, string? nameContains, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<SpaceSearchResultDto>> SearchSpacesAsync(
            IReadOnlyList<string>? disciplineNames, CancellationToken ct)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new TimeoutException("search failed");
            }

            return Throws is not null ? throw Throws : Task.FromResult(Results);
        }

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

            CapturedTenantId = tenantId.Value;
            CapturedActorId = actorId.Value;
            CapturedProfileId = profileId.Value;
            // Last: the test waits for this flag from another thread and then reads the values above.
            Invited = true;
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

    // #13789 — the logo of the space stands in its mark, in the list and on the pinned recommendation; a space without one keeps its letters.
    [Fact]
    public void ASpaceWithALogo_ShowsIt_AndOneWithoutKeepsItsLetters()
    {
        var recommended = ARecommendedStudio(Guid.NewGuid()) with { StudioLogoRef = "logo.pinned" };

        var cut = RenderRecommended(
            new RecordingRecommendationClient(recommended),
            [new SpaceSearchResultDto(Guid.NewGuid(), "Обрій", "obrii", ["Yoga"], "logo.abc"), new SpaceSearchResultDto(Guid.NewGuid(), "Лінія", "liniia", ["Yoga"])]);

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".fsp-avatar").Count));
        var sources = cut.FindAll(".fsp-avatar img").Select(i => i.GetAttribute("src")!.Split('?')[0]);
        Assert.Equal(["/media/logo.pinned", "/media/logo.abc"], sources);
        Assert.Equal("Л", cut.FindAll(".fsp-avatar")[2].TextContent);
    }
}
