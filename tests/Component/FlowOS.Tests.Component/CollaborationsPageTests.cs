using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1894 — canon violations: filled status pill, card chrome, raw GUID identity, wrong ARIA role,
// raw domain-error text. This covers the render-observable behaviours, not the CSS chrome directly
// (see the CSS-guard style used elsewhere for that).
public sealed class CollaborationsPageTests : FlowOSTestContext
{
    [Fact]
    public void ActiveCollaboration_ShowsResolvedStudioName_NotRawGuid()
    {
        // #1911 — CollaborationClient resolves TenantName once server-side; the page just renders what the DTO carries.
        var tenantId = Guid.NewGuid();
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Active", tenantName: "Sakura Yoga Studio")],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Find(".cl-row .cl-name").TextContent));
        Assert.DoesNotContain(tenantId.ToString()[..8], cut.Find(".cl-row").TextContent);
    }

    // #10732 (audit class К5) — a failed read is an error with a retry, never a page stuck on loading; the retry shows the collaborations once the read works.
    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_ThenTheRetryShowsTheList()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active", tenantName: "Sakura Yoga Studio")],
            FailingReads = 1,
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.Empty(cut.FindAll(".cl-row .cl-name"));

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Contains("Sakura Yoga Studio", cut.Find(".cl-row .cl-name").TextContent));
    }

    [Fact]
    public void UnresolvableTenant_FallsBackToGenericLabel_NotRawGuid()
    {
        var tenantId = Guid.NewGuid();
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(tenantId, "Active", tenantName: "")], // unresolved by CollaborationClient
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Studio", cut.Find(".cl-row .cl-name").TextContent));
        Assert.DoesNotContain(tenantId.ToString()[..8], cut.Find(".cl-row .cl-name").TextContent);
    }

    // Board Collaborations: a kicker «Викладання» stands over the heading, the same way as on the other pages of the teacher's space.
    [Fact]
    public void Heading_HasTheTeachingKickerAboveIt()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active", tenantName: "Студія «Ясень»")],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var head = cut.Find(".flow-list-head");
            Assert.Equal("P", head.Children[0].TagName);
            Assert.Contains("cl-kicker", head.Children[0].ClassName);
            Assert.Equal("H1", head.Children[1].TagName);
        });
    }

    // Board Collaborations: the tile carries the first letters of the first two words — «Студія «Ясень»» → «СЯ».
    [Fact]
    public void RowWithoutLogo_DrawsTheInitialsOfTheSpace()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active", tenantName: "Студія «Ясень»")],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("СЯ", cut.Find(".cl-avatar").TextContent));
    }

    // Board Collaborations: «Запрошення 1» (an invitation of a space, with the pill «Відповісти») above «Співпраці 3»;
    // the teacher's own request is not an invitation for them to answer, so it sits under «Співпраці».
    [Fact]
    public void Rows_AreGroupedIntoInvitationsAndCollaborations_WithACount()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own =
            [
                MakeDto(Guid.NewGuid(), "Invited", tenantName: "Ясень") with { InitiatedBy = CollaborationPartyRole.Studio },
                MakeDto(Guid.NewGuid(), "Invited", tenantName: "Обрій") with { InitiatedBy = CollaborationPartyRole.Practitioner },
                MakeDto(Guid.NewGuid(), "Active", tenantName: "Дихання"),
                MakeDto(Guid.NewGuid(), "Paused", tenantName: "Танцпростір") with { PausedBy = CollaborationPartyRole.Studio },
            ],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".cl-group").Count));
        var groups = cut.FindAll(".cl-group");
        Assert.Contains("1", groups[0].QuerySelector(".cl-eyebrow")!.TextContent);
        Assert.Single(groups[0].QuerySelectorAll(".cl-row"));
        Assert.Single(groups[0].QuerySelectorAll(".cl-pill"));
        Assert.Contains("3", groups[1].QuerySelector(".cl-eyebrow")!.TextContent);
        Assert.Equal(3, groups[1].QuerySelectorAll(".cl-row").Count);
        Assert.Single(groups[1].QuerySelectorAll(".cl-state"));
    }

    // The first row of the page (board Collaborations): the teacher finds a space from here.
    [Fact]
    public void FirstRow_FindsASpace()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient());

        var cut = RenderPage();

        Assert.Equal("/practitioner/find-space", cut.Find("a[name=collaborations-find-space]").GetAttribute("href"));
    }

    // The actions are round keys of the sheet, never text in a row (board CollaborationSheet, D52-K1).
    [Fact]
    public void ActiveRow_OpensASheet_WhoseKeysAreWritePauseEnd()
    {
        var space = Guid.NewGuid();
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(space, "Active", tenantName: "Простір Дихання")],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")).ToList();
            Assert.Equal(["Write", "Pause", "End"], labels);
        });
        Assert.Empty(cut.FindAll(".cl-row .ar-key"));
    }

    // Board CollaborationSheet: the head is the space's tile (its initials without a logo) beside its name.
    [Fact]
    public void TheSheet_HeadsWithTheSpacesTile_BesideItsName()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active", tenantName: "Простір Дихання")],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("ПД", cut.Find(".cs-head .cs-tile").TextContent);
            Assert.Equal("Простір Дихання", cut.Find(".cs-head .cs-title").TextContent);
        });
    }

    // Owner 04.11: «Сторінка простору ›» is a text link under the rows, not a key of the dock.
    [Fact]
    public void TheSpacesPage_IsATextLinkInTheSheet_NotAKey()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active", tenantName: "Простір Дихання") with { TenantSlug = "dykhannia" }],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() => Assert.Equal("/s/dykhannia", cut.Find("a[name=collaboration-space-page]").GetAttribute("href")));
        Assert.DoesNotContain(cut.FindAll(".fpa-key"), k => k.GetAttribute("aria-label") == "Space page");
    }

    // Owner 04.11 (#9444 layer 4): the sheet names what the space welcomes («Напрями»); it has no «Адреса» row — the domain does not show an address before a collaboration.
    [Fact]
    public void TheSheet_ShowsTheSpacesDisciplines_AndNoAddressRow()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active", tenantName: "Простір Дихання") with { TenantDisciplines = ["Yoga", "Hatha"] }],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() =>
        {
            var rows = cut.FindAll(".cs-row");
            var row = Assert.Single(rows);
            Assert.Contains("Yoga", row.QuerySelector(".cs-row-val")!.TextContent);
            Assert.Contains("Hatha", row.QuerySelector(".cs-row-val")!.TextContent);
        });
    }

    [Fact]
    public void TheSheet_HasNoDisciplinesRow_WhenTheSpaceDeclaredNone()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient { Own = [MakeDto(Guid.NewGuid(), "Active")] });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fpa-key")));
        Assert.Empty(cut.FindAll(".cs-row"));
    }

    [Fact]
    public void WriteKey_StartsAChatWithTheSpace()
    {
        var space = Guid.NewGuid();
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient { Own = [MakeDto(space, "Active")] });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());
        cut.WaitForAssertion(() => cut.Find(".fpa-key[aria-label=Write]").Click());

        Assert.EndsWith($"/me/messages/c/new?space={space}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // DEC-129 point 3: a pause is lifted only by the side that took it. A pause of the space leaves the teacher «Написати» and «Завершити».
    [Fact]
    public void PausedBySpace_SheetHasNoResume_AndSaysWhy()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Paused") with { PausedBy = CollaborationPartyRole.Studio }],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")).ToList();
            Assert.Equal(["Write", "End"], labels);
            Assert.NotEmpty(cut.Find(".cs-note").TextContent);
        });
    }

    // #9801 — boards CollaborationSheet and CollaborationPausedSheet: the caption carries the day the state began; a row that predates the date has the bare caption.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> OpenTheSheetOf(CollaborationDto dto)
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient { Own = [dto] });
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".cs-sub")));
        return cut;
    }

    [Fact]
    public void TheSheetOfAnActiveCollaboration_SaysSinceWhenItBecameActive()
    {
        var cut = OpenTheSheetOf(MakeDto(Guid.NewGuid(), "Active") with { ActivatedAt = new DateTimeOffset(2026, 5, 12, 9, 0, 0, TimeSpan.Zero) });

        Assert.Equal("collaboration active · since 12 May", cut.Find(".cs-sub").TextContent.Trim());
    }

    [Fact]
    public void TheSheetOfARowWithoutTheDate_HasTheBareCaption()
    {
        var cut = OpenTheSheetOf(MakeDto(Guid.NewGuid(), "Active"));

        Assert.Equal("collaboration active", cut.Find(".cs-sub").TextContent.Trim());
    }

    [Fact]
    public void TheSheetOfAPausedCollaboration_SaysWhoPausedItAndWhen()
    {
        var bySpace = OpenTheSheetOf(MakeDto(Guid.NewGuid(), "Paused") with { PausedBy = CollaborationPartyRole.Studio, PausedAt = new DateTimeOffset(2026, 10, 20, 9, 0, 0, TimeSpan.Zero) });
        Assert.Equal("the space paused the collaboration · 20 October", bySpace.Find(".cs-sub").TextContent.Trim());
    }

    [Fact]
    public void TheSheetOfACollaborationYouPaused_SaysSoWithTheDate()
    {
        var cut = OpenTheSheetOf(MakeDto(Guid.NewGuid(), "Paused") with { PausedBy = CollaborationPartyRole.Practitioner, PausedAt = new DateTimeOffset(2026, 10, 20, 9, 0, 0, TimeSpan.Zero) });

        Assert.Equal("you paused the collaboration · 20 October", cut.Find(".cs-sub").TextContent.Trim());
    }

    [Fact]
    public void PausedByTeacher_SheetOffersResume()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Paused") with { PausedBy = CollaborationPartyRole.Practitioner }],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fpa-key[aria-label=Resume]")));
        Assert.Empty(cut.FindAll(".cs-note"));
    }

    [Fact]
    public void InvitationOfASpace_SheetHasDeclineAndTheMainKeyWithoutALabel_AndNoWrite()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Invited") with { InitiatedBy = CollaborationPartyRole.Studio }],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")).ToList();
            Assert.Equal(["Decline", "Accept"], labels);
        });
        Assert.Equal(["Accept"], cut.Find(".ar-key--main").QuerySelectorAll(".ar-label").Select(l => l.TextContent.Trim()));
    }

    [Fact]
    public void InvitationOfASpace_RowNamesTheDirection_AndAnOwnRequestDoesNot()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own =
            [
                MakeDto(Guid.NewGuid(), "Invited", tenantName: "Ясень") with { InitiatedBy = CollaborationPartyRole.Studio, TenantDisciplines = ["hatha", "yoga-nidra"] },
                MakeDto(Guid.NewGuid(), "Invited", tenantName: "Обрій") with { InitiatedBy = CollaborationPartyRole.Practitioner, TenantDisciplines = ["hatha"] },
            ],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var captions = cut.FindAll("[data-testid=collaboration-row] .cl-caption").Select(c => c.TextContent).ToList();
            Assert.Equal("invites you to lead · Hatha", captions[0]);
            Assert.DoesNotContain("Hatha", captions[1]);
        });
    }

    [Fact]
    public void OwnRequest_SheetOffersWithdraw_NotAnAnswer()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Invited") with { InitiatedBy = CollaborationPartyRole.Practitioner }],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")).ToList();
            Assert.Equal(["Withdraw"], labels);
        });
    }

    [Fact]
    public void EndedRow_HasNoSheet()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient { Own = [MakeDto(Guid.NewGuid(), "Ended")] });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=collaboration-row]")));
        Assert.Empty(cut.FindAll("button[name=collaboration-open]"));
    }

    [Fact]
    public void FailedTransition_ShowsLocalizedDomainMessage_ViaAlertRole_NotRawErrorCode()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Invited") with { InitiatedBy = CollaborationPartyRole.Studio }],
            AcceptThrows = new InvalidOperationException("studio_collaboration.not_invited"),
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());
        cut.WaitForAssertion(() => cut.Find(".fpa-key.ar-key--main").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]")));
        Assert.DoesNotContain("studio_collaboration.not_invited", cut.Markup);
    }

    // #5505 — a refused transition must show the refusal, not «Collaboration accepted.» under role=alert. Assert the words, not the wrapper.
    [Fact]
    public void FailedTransition_ShowsTheRefusal_NotTheSuccessMessage()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Invited") with { InitiatedBy = CollaborationPartyRole.Studio }],
            AcceptThrows = new InvalidOperationException("studio_collaboration.not_invited"),
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());
        cut.WaitForAssertion(() => cut.Find(".fpa-key.ar-key--main").Click());

        cut.WaitForAssertion(() =>
        {
            var banner = cut.Find("[role=alert]").TextContent;
            Assert.Equal(
                FlowOS.BuildingBlocks.Application.Errors.DomainErrorLocalizer.Localize("studio_collaboration.not_invited"),
                banner.Trim());
        });
    }

    [Fact]
    public void SuccessfulTransition_ClosesTheSheet_AndUsesStatusRole_NotAlert()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Invited") with { InitiatedBy = CollaborationPartyRole.Studio }],
        });

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());
        cut.WaitForAssertion(() => cut.Find(".fpa-key.ar-key--main").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=status]")));
        Assert.Empty(cut.FindAll("[role=alert]"));
        Assert.Empty(cut.FindAll(".cs-sheet"));
    }

    // Board CollaborationSheet, «Завершити» (rose; D52-R11): it closes the sheet at once — no reason form — and the row reads as ended, while the command is held
    // back by the toast «Співпрацю завершено · Скасувати». An ended collaboration is terminal, so «Скасувати» means «not sent yet».
    [Fact]
    public async Task End_ClosesTheSheetAtOnce_AndUndoSendsNothing()
    {
        var client = new FakeCollaborationClient { Own = [MakeDto(Guid.NewGuid(), "Active")] };
        Services.AddSingleton<ICollaborationClient>(client);
        var notices = Services.GetRequiredService<FlowOS.Web.Components.ShellNotices>();

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());
        cut.WaitForAssertion(() => cut.Find(".fpa-key[aria-label=End]").Click());

        cut.WaitForAssertion(() => Assert.NotNull(notices.Toast));
        Assert.Empty(cut.FindAll(".cs-sheet"));
        Assert.Empty(cut.FindAll("button[name=collaboration-open]"));
        Assert.Equal(0, client.EndCalls);

        var toast = notices.Toast!;
        notices.DismissToast(toast, commit: false);
        await toast.Undo!();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name=collaboration-open]")));
        Assert.Equal(0, client.EndCalls);
    }

    // Every other way a toast ends — its clock, another toast, the circuit closing — sends the end.
    [Fact]
    public void End_IsSentWhenTheToastEnds()
    {
        var client = new FakeCollaborationClient { Own = [MakeDto(Guid.NewGuid(), "Active")] };
        Services.AddSingleton<ICollaborationClient>(client);
        var notices = Services.GetRequiredService<FlowOS.Web.Components.ShellNotices>();

        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("[data-testid=collaboration-row]").Click());
        cut.WaitForAssertion(() => cut.Find(".fpa-key[aria-label=End]").Click());
        cut.WaitForAssertion(() => Assert.NotNull(notices.Toast));

        notices.DismissToast();

        // The commit is fire-and-forget on the thread pool (ShellNotices.RunCommit), so wait for it, not for a render.
        Assert.True(SpinWait.SpinUntil(() => client.EndCalls == 1, TimeSpan.FromSeconds(5)));
        Assert.Equal(PractitionerCollaborationEndReasons.ByPractitioner, client.LastEndReason);
    }

    // «Запросити» and «Відкрити студію» are not on the board: the space invites from «Ведучі».
    [Fact]
    public void Page_HasNoHostInviteOrOpenStudioLink()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient());
        var cut = RenderPage(AppFacet.Host);

        Assert.Empty(cut.FindAll(".cl-invite"));
        Assert.Empty(cut.FindAll("a[href='/onboarding/host']"));
    }

    // #4968 — the empty hint must not claim the profile has to become active: every viewer of this page already has one.
    [Fact]
    public void EmptyState_DoesNotClaimTheProfileMustBecomeActive()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient());

        var cut = RenderPage(AppFacet.Teacher);

        var hint = cut.Find(".cl-empty-body").TextContent;
        Assert.NotEmpty(hint);
        Assert.DoesNotContain("profile is active", hint, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("profile becomes active", hint, StringComparison.OrdinalIgnoreCase);
    }

    // #6289 — Порука was a bare ⭐ whose meaning lived only in a title=, invisible on touch. A status is text.
    [Fact]
    public void PorukaBadge_SaysWhatItMeans_InText_NotATitle()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active") with { PorukaGranted = true }],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-poruka-badge")));
        var badge = cut.Find(".cl-poruka-badge");
        Assert.Null(badge.GetAttribute("title"));
        Assert.Contains("Vouched for by the studio", badge.TextContent);
    }

    // #6312 — «Порука»/«Poruka» read as mutual cover-up or loan-guarantor vocabulary; the owner-picked replacement is «Студія ручається».
    [Fact]
    public void PorukaBadge_DoesNotShowTheOldWord()
    {
        Services.AddSingleton<ICollaborationClient>(new FakeCollaborationClient
        {
            Own = [MakeDto(Guid.NewGuid(), "Active") with { PorukaGranted = true }],
        });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".cl-poruka-badge")));
        var badge = cut.Find(".cl-poruka-badge");
        Assert.DoesNotContain("Порук", badge.TextContent);
        Assert.DoesNotContain("Poruka", badge.TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(AppFacet? activeFacet = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        if (activeFacet is { } facet)
            ViewAs(facet);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CollaborationsPage>());
    }

    private static CollaborationDto MakeDto(Guid tenantId, string status, Guid? id = null, string tenantName = "Studio") =>
        new(id ?? Guid.NewGuid(), tenantId, Guid.NewGuid(), Guid.NewGuid(), status, PorukaGranted: false, TenantName: tenantName);

    private sealed class FakeCollaborationClient : ICollaborationClient
    {
        public IReadOnlyList<CollaborationDto> Own { get; set; } = [];
        public Exception? AcceptThrows { get; set; }
        // End runs on the thread pool (ShellNotices.RunCommit) while the test thread spins on EndCalls. The reason is written first and the
        // count published after it with a full fence, so a test that sees the count also sees the reason — the other order read a null
        // reason on CI (End_IsSentWhenTheToastEnds, 2026-11-13).
        private int _endCalls;
        private volatile string? _lastEndReason;

        public int EndCalls => Volatile.Read(ref _endCalls);
        public string? LastEndReason => _lastEndReason;

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(Own);
        }

        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(
            PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([.. Own.Where(c => c.Status == "Active")]);

        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(!Own.Any(c => c.Status == "Active"));

        public Task<CollaborationDto> InviteAsync(
            TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy, CancellationToken cancellationToken,
            Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();

        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken) =>
            AcceptThrows is not null ? throw AcceptThrows : Task.FromResult(Own.First(c => c.Id == id.Value) with { Status = "Active" });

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
        {
            _lastEndReason = reasonCode;
            Interlocked.Increment(ref _endCalls);
            return Task.FromResult(Own.First(c => c.Id == id.Value) with { Status = "Ended" });
        }

        public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
