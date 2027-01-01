using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7443 / DEC-258 D23-L1 — «Ведучі»: teachers and instructors in two groups, an invited person who has not answered in the
// teachers' group as «запрошення надіслано · чекає», and «+ Додати інструктора» at the bottom.
public sealed class InstructorsSettingsBodyTests : FlowOSTestContext
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly IStudioInstructorClient _client = Substitute.For<IStudioInstructorClient>();
    private readonly IInstructorInvitationClient _invitations = Substitute.For<IInstructorInvitationClient>();

    private readonly ICollaborationClient _collaborations = Substitute.For<ICollaborationClient>();

    private readonly ILeaderCardClient _cards = Substitute.For<ILeaderCardClient>();

    public InstructorsSettingsBodyTests()
    {
        Services.AddSingleton(_collaborations);
        Services.AddSingleton(_client);
        Services.AddSingleton(_cards);
        Services.AddSingleton(_invitations);
        _invitations.GetPendingTargetsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        foreach (var module in new[] { "sheet-swipe", "sheet-focus", "panel-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
    }

    private static StudioLeaderDto Leader(
        string name, Guid? linkedActorId = null, string? avatarUrl = null, int future = 0, bool onPage = false, params string[] disciplines) =>
        new(Guid.NewGuid(), name, linkedActorId, avatarUrl, null, onPage, future, disciplines);

    private void Returns(params StudioLeaderDto[] leaders)
    {
        _client.GetLeadersAsync(_tenant, Arg.Any<CancellationToken>()).Returns(leaders);
        HasCards(leaders);
    }

    private void HasCards(params StudioLeaderDto[] leaders)
    {
        foreach (var leader in leaders)
            _cards.GetAsync(_tenant, leader.Id, Arg.Any<CancellationToken>()).Returns(new LeaderCardDto(leader, [], [], null, null));
    }

    private IRenderedComponent<InstructorsSettingsBody> RenderBody() =>
        Render<InstructorsSettingsBody>(p => p.Add(c => c.Tenant, _tenant));

    private static List<string> Groups(IRenderedComponent<InstructorsSettingsBody> cut) =>
        cut.FindAll(".ld-eyebrow").Select(e => System.Text.RegularExpressions.Regex.Replace(e.QuerySelector("span")!.TextContent, @" · \d+$", string.Empty)).ToList();

    // #13599 — board Leaders: the space's name above the title.
    [Fact]
    public void TheSpacesName_StandsAboveTheTitle()
    {
        Returns(Leader("Анна"));
        Services.GetRequiredService<FlowOS.Web.Admin.IStudioSettingsClient>()
            .GetAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<FlowOS.Web.Admin.StudioSettingsDto?>(new("Простір Дихання", null, null, null, null, "Europe/Kyiv", false, false)));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal("Простір Дихання", cut.Find(".ld-head .sp-plate--plain").TextContent.Trim()));
    }

    // #13557 — board Leaders: the owner's row opens with the role.
    [Fact]
    public void TheOwnersRow_SaysSo_BeforeTheClasses()
    {
        Returns(Leader("Анна", future: 2) with { IsOwner = true }, Leader("Борис", future: 1));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        var captions = cut.FindAll(".ld-row .ld-caption").Select(c => c.TextContent.Trim()).ToList();
        Assert.StartsWith("owner · ", captions[0]);
        Assert.DoesNotContain("owner", captions[1]);
    }

    // D39-S7: «Знайти заміну» is offered only while the leader has classes ahead; both keys open the removal sheet.
    [Fact]
    public void ALeaderRow_SwipesToRemoval_AndOffersAReplacementOnlyWithClassesAhead()
    {
        Returns(Leader("Анна", future: 2), Leader("Борис"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        var rows = cut.FindAll(".ld-row").ToList();
        Assert.Equal(["Find replacement", "Remove"], rows[0].QuerySelectorAll(".fsr-key").Select(k => k.TextContent.Trim()));
        Assert.Equal(["Remove"], rows[1].QuerySelectorAll(".fsr-key").Select(k => k.TextContent.Trim()));

        rows[1].QuerySelector(".fsr-key")!.Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".lr-sheet")));
    }

    [Fact]
    public void EmptyRoster_DrawsBothSectionHeadersWithTheirActions_AndNoEmptyLine()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-group").Count));
        Assert.Empty(cut.FindAll(".ld-empty"));
        Assert.Empty(cut.FindAll(".ld-list"));
        Assert.Equal(["Teachers", "Instructors"], Groups(cut).Select(g => g.Trim()).ToList());
        Assert.Equal(["Teachers · 0", "Instructors · 0"], cut.FindAll(".ld-eyebrow").Select(e => e.QuerySelector("span")!.TextContent.Trim()).ToList());
        Assert.Equal("+ Add", cut.Find("button[name=leader-add-head]").TextContent.Trim());
        Assert.Equal("+ Invite", cut.Find("button[name=leader-invite-head]").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fha-cell"));                          // no key in the page head any more (D52-X6a)
    }

    // `?invite=1` (D52-K1, #9505): the header pill «Запросити викладача» of «Актуальне» lands here with the search already open (once: `_inviteOnLoadDone`).
    [Fact]
    public void OpenInviteOnLoad_OpensTheInviteSearchAtOnce()
    {
        Returns();
        var cut = Render<InstructorsSettingsBody>(p => p.Add(c => c.Tenant, _tenant).Add(c => c.OpenInviteOnLoad, true));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("input[name=leader-invite-search]")));
    }

    [Fact]
    public void WithoutTheParameter_TheInviteSearchStaysClosed()
    {
        Returns();
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[name=leader-invite-head]")));
        Assert.Empty(cut.FindAll("input[name=leader-invite-search]"));
    }

    [Fact]
    public void TeachersAndInstructors_AreSplitIntoTwoGroups_WithTheirCounts()
    {
        Returns(Leader("Maria", Guid.NewGuid()), Leader("Ostap"), Leader("Iryna"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-group").Count));
        Assert.Equal(["Teachers", "Instructors"], Groups(cut));
        var counts = cut.FindAll(".ld-eyebrow").Select(e => e.QuerySelector("span")!.TextContent.Trim()).ToList();
        Assert.Equal(["Teachers · 1", "Instructors · 2"], counts);
    }

    [Fact]
    public void AnInstructorHasADashedCircle_ATeacherDoesNot()
    {
        Returns(Leader("Maria", Guid.NewGuid()), Leader("Ostap"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        Assert.Single(cut.FindAll(".ld-avatar--dashed"));
        Assert.Equal("OSTAP"[..1], cut.Find(".ld-avatar--dashed").TextContent[..1]);
    }

    [Fact]
    public void AnInvitedPerson_IsListedWithTheTeachers_AsInvitationSentAndWaiting()
    {
        var anna = Leader("Anna");
        Returns(anna, Leader("Ostap"));
        _invitations.GetPendingTargetsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new HashSet<Guid> { anna.Id });

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-group").Count));
        var teacherRow = cut.FindAll(".ld-group")[0].QuerySelector(".ld-row")!;
        Assert.Equal("Anna", teacherRow.QuerySelector(".ld-name")!.TextContent);
        Assert.Equal("invitation sent", teacherRow.QuerySelector(".ld-caption")!.TextContent);
        Assert.Equal("waiting", teacherRow.QuerySelector(".ld-state")!.TextContent);
    }

    [Fact]
    public void Caption_NamesTheClassesTheLeaderStillLeads_AndThePage()
    {
        Returns(Leader("Ostap", future: 3, onPage: true), Leader("Iryna", disciplines: ["yoga-nidra"]));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        var captions = cut.FindAll(".ld-row")
            .ToDictionary(r => r.QuerySelector(".ld-name")!.TextContent, r => r.QuerySelector(".ld-caption")!.TextContent);
        Assert.Equal("leads 3 classes · on the page", captions["Ostap"]);
        Assert.Equal("yoga-nidra", captions["Iryna"]);
    }

    [Fact]
    public void Rows_AreOrderedByName_WithinAGroup()
    {
        Returns(Leader("Tetiana"), Leader("Anna"), Leader("Maryna"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".ld-row").Count));
        Assert.Equal(["Anna", "Maryna", "Tetiana"], cut.FindAll(".ld-name").Select(n => n.TextContent).ToList());
    }

    [Fact]
    public void Avatar_RendersWhenSet_AndInitialsWhenNot()
    {
        Returns(Leader("With Photo", avatarUrl: "/media/a.jpg"), Leader("Without Photo"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        Assert.Equal("/media/a.jpg", Assert.Single(cut.FindAll("img.ld-avatar")).GetAttribute("src"));
        Assert.Equal("WP", cut.Find("span.ld-avatar").TextContent);
    }

    [Fact]
    public void LoadFailure_ShowsRetry_AndDoesNotPretendTheListIsEmpty()
    {
        _client.GetLeadersAsync(_tenant, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Could not load instructors", cut.Markup));
        Assert.Empty(cut.FindAll(".ld-empty"));
    }

    [Fact]
    public void WithoutATenant_NeverQueriesTheClients()
    {
        var cut = Render<InstructorsSettingsBody>();

        Assert.Empty(cut.FindAll(".ld-row"));
        _client.DidNotReceiveWithAnyArgs().GetLeadersAsync(default, default);
        _invitations.DidNotReceiveWithAnyArgs().GetPendingTargetsAsync(default, default);
    }

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    // A row leads to the leader's address; the page hands the address back as the parameter.
    private void Open(IRenderedComponent<InstructorsSettingsBody> cut, string name)
    {
        cut.FindAll(".ld-row").Single(r => r.QuerySelector(".ld-name")!.TextContent == name).QuerySelector("button.ld-main")!.Click();
        cut.Render(p => p.Add(c => c.LeaderId, Guid.Parse(Nav.Uri[(Nav.Uri.LastIndexOf('/') + 1)..])));
        cut.WaitForElement(".lc-name");
    }

    private void OpenContacts(IRenderedComponent<InstructorsSettingsBody> cut, string name)
    {
        Open(cut, name);
        cut.Find("[data-testid=leader-card-contacts]").Click();
        cut.WaitForElement(".ls-sheet");
    }

    [Fact]
    public void Contacts_OpenTheForm_WithTheNameAndPhoneToEdit()
    {
        var ostap = Leader("Ostap") with { Phone = "+380671234567" };
        Returns(ostap);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenContacts(cut, "Ostap");

        var sheet = cut.WaitForElement(".ls-sheet");
        Assert.Contains("Instructor · no account", sheet.TextContent);
        Assert.Equal("Ostap", cut.Find("input[name=leader-name]").GetAttribute("value"));
        Assert.Equal("+380671234567", cut.Find("input[name=leader-phone]").GetAttribute("value"));
    }

    [Fact]
    public void SavingTheSheet_UpdatesTheInstructor_AndReloadsTheList()
    {
        var ostap = Leader("Ostap");
        Returns(ostap);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenContacts(cut, "Ostap");

        cut.Find("input[name=leader-name]").Change("Ostap H.");
        cut.Find("input[name=leader-phone]").Change("+380671112233");
        cut.WaitForElement(".fpa-key[aria-label=Save], .fpa-key[aria-label=Add]").Click();

        cut.WaitForAssertion(() => _client.Received(1).UpdateAsync(_tenant, ostap.Id, "Ostap H.", "+380671112233", Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ls-sheet")));
        cut.WaitForElement(".lc-name");   // back on the page of the leader
        _client.Received(2).GetLeadersAsync(_tenant, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ATeachersPage_HasNoFormAndNoInvitation()
    {
        Returns(Leader("Maria", Guid.NewGuid()));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        Open(cut, "Maria");

        Assert.Equal("teacher", cut.Find(".lc-sub").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=leader-card-contacts]"));
        Assert.Empty(cut.FindAll("button[name=leader-show]"));
        Assert.Empty(cut.FindAll(".fpa-key[aria-label=Invite]"));
    }

    [Fact]
    public void ATeacherSheet_OffersTheOneKeyWrite_ThatOpensANewChatWithThemAsTheSpace_AnInstructorHasNone()
    {
        var teacher = Guid.NewGuid();
        Returns(Leader("Maria", teacher), Leader("Ostap"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        Open(cut, "Maria");

        var key = cut.WaitForElement(".fpa-key[aria-label=Write]");
        Assert.Equal("Write", key.GetAttribute("aria-label"));
        key.Click();

        Assert.EndsWith($"/me/messages/c/new?with={teacher}&as={_tenant.Value}", Nav.Uri);

        Open(cut, "Ostap");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fpa-key[aria-label=Write]")));
    }

    [Fact]
    public void TheShowSwitch_WritesThroughTheClient()
    {
        var ostap = Leader("Ostap");
        Returns(ostap);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        Open(cut, "Ostap");

        cut.Find("button[name=leader-show]").Click();

        cut.WaitForAssertion(() => _client.Received(1).SetShowOnPublicPageAsync(_tenant, ostap.Id, true, Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("button[name=leader-show]").GetAttribute("aria-checked")));
    }

    [Fact]
    public void Invite_ShowsTheLink_AndSaysSoWhenSmsIsNotConfigured()
    {
        var ostap = Leader("Ostap") with { Phone = "+380671234567" };
        Returns(ostap);
        _invitations.InviteAsync(_tenant, ostap.Id, "Ostap", "+380671234567", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Modules.Practitioner.Application.Commands.InstructorInvitationIssued(
                FlowOS.Modules.Practitioner.Domain.Invitations.InstructorInvitationId.New(), "tok123", new DateTimeOffset(2099, 5, 15, 0, 0, 0, TimeSpan.Zero),
                FlowOS.Modules.Practitioner.Application.Commands.InstructorInvitationDeliveryOutcome.SmsNotConfigured,
                FlowOS.Modules.Practitioner.Application.Commands.InstructorInvitationIssued.SmsUnavailable));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        Open(cut, "Ostap");

        cut.WaitForElement(".fpa-key[aria-label=Invite]").Click();

        cut.WaitForAssertion(() => Assert.EndsWith("/invite/tok123", cut.Find(".lc-link-url").TextContent));
        Assert.Contains("SMS is not set up", cut.Find(".lc-link-note").TextContent);
        Assert.Equal(cut.Find(".lc-link-url").TextContent, cut.Find("button[name=leader-copy-link]").GetAttribute("data-copy"));
    }

    [Fact]
    public void TheAddButton_OpensTheCreateSheet_AndCreatesWithNameAndPhone()
    {
        Returns();
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[name=leader-add-head]")));

        cut.Find("button[name=leader-add-head]").Click();
        cut.WaitForElement(".ls-sheet");
        cut.Find("input[name=leader-name]").Change("Sofia");
        cut.Find("input[name=leader-phone]").Change("+380501112233");
        cut.WaitForElement(".fpa-key[aria-label=Save], .fpa-key[aria-label=Add]").Click();

        cut.WaitForAssertion(() => _client.Received(1).CreateWithPhoneAsync(_tenant, "Sofia", "+380501112233", Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void ADomainRefusal_IsShownInTheSheet_NotSwallowed()
    {
        Returns(Leader("Ostap"));
        _client.UpdateAsync(_tenant, Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("scheduling.instructor_phone_invalid"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenContacts(cut, "Ostap");

        cut.WaitForElement(".fpa-key[aria-label=Save], .fpa-key[aria-label=Add]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ls-message")));
        Assert.NotEmpty(cut.FindAll(".ls-sheet"));
    }

    // The archived leader's page has nobody to show, so the address goes back to the list.
    [Fact]
    public void AfterTheRemoval_TheAddressIsTheList()
    {
        var ostap = Leader("Ostap");
        IReadOnlyList<StudioLeaderDto> before = [ostap], after = [];
        _client.GetLeadersAsync(_tenant, Arg.Any<CancellationToken>()).Returns(before);
        _client.When(c => c.ArchiveAsync(_tenant, ostap.Id, Arg.Any<CancellationToken>()))
            .Do(_ => _client.GetLeadersAsync(_tenant, Arg.Any<CancellationToken>()).Returns(after));
        HasCards(ostap);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenRemoval(cut, "Ostap");

        cut.WaitForElement(".fpa-key[aria-label=Remove]").Click();

        cut.WaitForAssertion(() => Assert.EndsWith("/practitioner/instructors", Nav.Uri));
    }

    [Fact]
    public void TheCardOfALeader_IsASheetOverTheList_WithTheirRowMarked_AndTheCloseLeadsToTheList()
    {
        Returns(Leader("Maria", Guid.NewGuid()), Leader("Ostap"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        Open(cut, "Ostap");

        Assert.Contains("Ostap", Assert.Single(cut.FindAll(".ld-row[aria-current=true]")).TextContent);
        Assert.Single(cut.FindAll(".fmd--sheet"));   // D52-K37: a sheet over the list on a phone, not a page in its place

        cut.Find("button[name=leader-card-close]").Click();

        Assert.EndsWith("/practitioner/instructors", Nav.Uri);
    }

    [Fact]
    public void TheListAboveTheCard_ClosesItOnATap()
    {
        Returns(Leader("Ostap"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        Open(cut, "Ostap");

        cut.Find(".fmd-scrim").Click();

        Assert.EndsWith("/practitioner/instructors", Nav.Uri);
    }

    [Fact]
    public void TheFocus_EntersTheCard_AndReturnsToTheList_SoEscIsHeard()
    {
        var focus = JSInterop.SetupModule($"./js/panel-focus.js?v={FlowOS.Web.AssetVersion.OfScript("panel-focus")}");
        focus.Mode = Bunit.JSRuntimeMode.Loose;
        Returns(Leader("Ostap"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));

        Open(cut, "Ostap");
        cut.WaitForAssertion(() => Assert.Single(focus.Invocations["open"]));
        cut.Find(".fmd-detail").KeyDown("Escape");

        Assert.EndsWith("/practitioner/instructors", Nav.Uri);
        cut.Render(p => p.Add(x => x.LeaderId, (Guid?)null));
        cut.WaitForAssertion(() => Assert.Single(focus.Invocations["close"]));
        Assert.Empty(cut.FindAll(".fmd-detail"));
    }

    private void OpenRemoval(IRenderedComponent<InstructorsSettingsBody> cut, string name)
    {
        Open(cut, name);
        cut.WaitForElement(".fpa-key[aria-label=Remove]").Click();
        cut.WaitForElement(".lr-sheet");
    }

    [Fact]
    public void Removal_WithFutureClasses_NamesThemInRed_AndTheMainKeyIsReplace()
    {
        Returns(Leader("Ostap", future: 2) with { Phone = "+380671234567" });
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));

        OpenRemoval(cut, "Ostap");

        Assert.Contains("Remove Ostap?", cut.Find(".lr-title").TextContent);
        Assert.Contains("2 · a replacement is needed", cut.Find(".lr-row-val--bad").TextContent);
        Assert.Contains("stay in the history", cut.Find(".lr-sheet").TextContent);
        Assert.Contains("will be deleted", cut.Find(".lr-sheet").TextContent);
        Assert.Equal("Replace on 2 classes", cut.WaitForElement(".fpa-key[aria-label^='Replace on']").GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll(".fpa-key[aria-label=Remove]"));
    }

    [Fact]
    public void Replace_HandsTheClassesToTheChosenInstructor_ThenTheMainKeyIsRemove_AndArchives()
    {
        var ostap = Leader("Ostap", future: 2);
        var iryna = Leader("Iryna", disciplines: ["yoga"]);
        HasCards(ostap, iryna);
        _client.GetLeadersAsync(_tenant, Arg.Any<CancellationToken>()).Returns(
            [ostap, iryna],
            [ostap with { FutureClasses = 0 }, iryna with { FutureClasses = 2 }],
            [ostap with { FutureClasses = 0 }, iryna with { FutureClasses = 2 }]);
        _client.ReplaceFutureClassesAsync(_tenant, ostap.Id, iryna.Id, Arg.Any<CancellationToken>()).Returns(2);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        OpenRemoval(cut, "Ostap");

        cut.WaitForElement(".fpa-key[aria-label^='Replace on']").Click();
        cut.WaitForElement(".lr-list");
        Assert.Single(cut.FindAll("button[name=leader-replace-with]"));
        cut.Find("button[name=leader-replace-with]").Click();

        cut.WaitForAssertion(() => _client.Received(1).ReplaceFutureClassesAsync(_tenant, ostap.Id, iryna.Id, Arg.Any<CancellationToken>()));
        cut.WaitForElement(".fpa-key[aria-label=Remove]").Click();

        cut.WaitForAssertion(() => _client.Received(1).ArchiveAsync(_tenant, ostap.Id, Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".lr-sheet")));
    }

    [Fact]
    public void Replace_WithNoOtherInstructor_SaysSo_InsteadOfAnEmptyList()
    {
        Returns(Leader("Ostap", future: 1));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenRemoval(cut, "Ostap");

        cut.WaitForElement(".fpa-key[aria-label^='Replace on']").Click();

        cut.WaitForElement(".lr-hint");
        Assert.Empty(cut.FindAll("button[name=leader-replace-with]"));
    }

    [Fact]
    public void Removal_WithNothingLeft_ArchivesAtOnce()
    {
        var ostap = Leader("Ostap");
        Returns(ostap);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenRemoval(cut, "Ostap");

        Assert.Contains("none", cut.Find(".lr-row-val").TextContent);
        cut.WaitForElement(".fpa-key[aria-label=Remove]").Click();

        cut.WaitForAssertion(() => _client.Received(1).ArchiveAsync(_tenant, ostap.Id, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void ARaceOnTheFutureClasses_ShowsTheNewCount_AndDoesNotClose()
    {
        var ostap = Leader("Ostap");
        Returns(ostap);
        _client.ArchiveAsync(_tenant, ostap.Id, Arg.Any<CancellationToken>()).ThrowsAsync(new InstructorHasFutureClassesException(3));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenRemoval(cut, "Ostap");

        cut.WaitForElement(".fpa-key[aria-label=Remove]").Click();

        cut.WaitForAssertion(() => Assert.Contains("3 · a replacement is needed", cut.Find(".lr-row-val--bad").TextContent));
        Assert.NotEmpty(cut.FindAll(".lr-message"));
    }

    [Fact]
    public void Back_ClosesTheRemovalSheet_WithoutWriting()
    {
        Returns(Leader("Ostap"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        OpenRemoval(cut, "Ostap");

        cut.WaitForElement(".fpa-key[aria-label=Back]").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".lr-sheet")));
        _client.DidNotReceiveWithAnyArgs().ArchiveAsync(default, default, default);
    }

    [Fact]
    public void ATeacher_CanOnlyBeRemoved_ByEndingTheCollaboration_WithAReason()
    {
        var actor = Guid.NewGuid();
        var maria = Leader("Maria", actor);
        Returns(maria);
        var collaborationId = Guid.NewGuid();
        _collaborations.GetLiveCollaborationsByTenantAsync(_tenant, Arg.Any<CancellationToken>()).Returns(
            [new CollaborationDto(collaborationId, _tenant.Value, actor, Guid.NewGuid(), nameof(CollaborationStatus.Active), false)]);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Host"), new Claim("tenant_id", _tenant.Value.ToString())], "test"));
        var cut = Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<InstructorsSettingsBody>(b => b.Add(c => c.Tenant, _tenant).Add(c => c.LeaderId, maria.Id)));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));

        cut.WaitForElement(".lc-name");
        cut.WaitForElement(".fpa-key[aria-label=Remove]").Click();
        cut.WaitForElement(".lr-sheet");

        Assert.True(cut.WaitForElement(".fpa-key[aria-label=Remove]").HasAttribute("disabled"));
        // The card finishes loading after the first render and replaces the chips: click again until the choice is taken.
        cut.WaitForAssertion(() =>
        {
            cut.FindAll(".lr-sheet .opt-chip").Last().Click();
            Assert.NotEmpty(cut.FindAll(".fpa-key[aria-label=Remove]:not([disabled])"));
        });
        cut.Find(".fpa-key[aria-label=Remove]").Click();

        cut.WaitForAssertion(() => _collaborations.Received(1).EndAsync(
            CollaborationId.From(collaborationId), Arg.Any<string>(), Arg.Any<CollaborationParty>(), Arg.Any<CancellationToken>()));
    }

    // #9352 (boards Leaders, LeadersInviteSheet, LeaderSheetInvited; the design chat 03.11): «+ Запросити викладача» sends an invitation to a FlowOS teacher; it waits as a row of «Викладачі», and its card withdraws it.
    private static TeacherInviteRow Invitable(string name, string discipline = "хатха", string city = "Київ") =>
        new(Guid.NewGuid(), Guid.NewGuid(), name, null, [discipline], city, TeacherInviteState.Invitable);

    private ILeaderInviteClient InviteClient()
    {
        var invites = Substitute.For<ILeaderInviteClient>();
        invites.GetInvitedAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([]));
        Services.AddSingleton(invites);
        return invites;
    }

    // #9444 (boards LeadersRequests, LeaderRequestSheet; owner 03.11): a teacher's request for space arrives in «Ведучі» as the section «Запити від викладачів» ABOVE «Викладачі», with the pill «Відповісти».
    private static TeacherInviteRow ARequest(string name = "Олена Дмитренко") =>
        new(Guid.NewGuid(), Guid.NewGuid(), name, null, ["хатха", "пранаяма"], "Київ", TeacherInviteState.Pending, Guid.NewGuid(), new DateTimeOffset(2026, 11, 2, 9, 0, 0, TimeSpan.Zero), "olena");

    [Fact]
    public void ATeachersRequest_IsASectionAboveTeachers_WithACountAndThePillReply()
    {
        Returns();
        var invites = InviteClient();
        var request = ARequest();
        invites.GetRequestsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([request]));
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name=leader-request-open]")));

        var groups = cut.FindAll(".ld-group");
        Assert.Contains("Requests from teachers", groups[0].QuerySelector(".ld-eyebrow")!.TextContent);
        Assert.Contains("1", groups[0].QuerySelector(".ld-eyebrow")!.TextContent);
        Assert.Contains("Олена Дмитренко", groups[0].TextContent);
        Assert.Contains("wants to lead with you", groups[0].QuerySelector(".ld-caption")!.TextContent);
        Assert.Single(groups[0].QuerySelectorAll("button[name=leader-request-reply]"));
    }

    // The sheet: name, «Викладач FlowOS · запит <дата>», disciplines, city, a link to the public page; the foot carries only «Відхилити» and the main key — NO «Написати» (it comes after acceptance, DEC-397).
    [Fact]
    public void TheRequestsSheet_HasDeclineAndTheMainKey_AndNoWrite()
    {
        Returns();
        var invites = InviteClient();
        invites.GetRequestsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([ARequest()]));
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=leader-request-open]").Click());

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fpa-key").Select(k => k.GetAttribute("aria-label")).ToList();
            Assert.Equal(["Decline", "Accept"], labels);
        });
        Assert.Equal(["Accept"], cut.WaitForElement(".fpa-key.ar-key--main").QuerySelectorAll(".ar-label").Select(l => l.TextContent.Trim()));
        Assert.Equal("/p/olena", cut.Find("a[name=leader-request-profile]").GetAttribute("href"));
        Assert.Contains("хатха", cut.Find(".lrs-sheet").TextContent);
    }

    [Fact]
    public void TheMainKey_AcceptsTheRequest_AndTheSheetCloses()
    {
        Returns();
        var invites = InviteClient();
        var request = ARequest();
        invites.GetRequestsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([request]));
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=leader-request-open]").Click());
        cut.WaitForAssertion(() => cut.WaitForElement(".fpa-key.ar-key--main").Click());

        cut.WaitForAssertion(() => invites.Received(1).AnswerRequestAsync(request.CollaborationId!.Value, true, Arg.Any<CollaborationParty>(), Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".lrs-sheet")));
    }

    [Fact]
    public void Decline_AnswersNo()
    {
        Returns();
        var invites = InviteClient();
        var request = ARequest();
        invites.GetRequestsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([request]));
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=leader-request-open]").Click());
        cut.WaitForAssertion(() => cut.WaitForElement(".fpa-key[aria-label=Decline]").Click());

        cut.WaitForAssertion(() => invites.Received(1).AnswerRequestAsync(request.CollaborationId!.Value, false, Arg.Any<CollaborationParty>(), Arg.Any<CancellationToken>()));
    }

    // A refusal (the request was already answered meanwhile, …) is shown in the sheet as it is and the sheet stays.
    [Fact]
    public void ARefusedAnswer_IsShownInTheSheet_AndItStaysOpen()
    {
        Returns();
        var invites = InviteClient();
        invites.GetRequestsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([ARequest()]));
        invites.AnswerRequestAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CollaborationParty>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("studio_collaboration.not_invited")));
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=leader-request-open]").Click());
        cut.WaitForAssertion(() => cut.WaitForElement(".fpa-key.ar-key--main").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[role=alert]")));
        Assert.Single(cut.FindAll(".lrs-sheet"));
    }

    [Fact]
    public void NoRequests_NoSection()
    {
        Returns();
        InviteClient();
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[name=leader-request-open]")));
        Assert.DoesNotContain("Requests from teachers", cut.Markup);
    }

    [Fact]
    public void InviteTeacher_OpensTheSearch_WhoseRowsCarryTheirThreeStates()
    {
        Returns();
        var invites = InviteClient();
        var invitable = Invitable("Олена Дмитренко");
        var pending = invitable with { ProfileId = Guid.NewGuid(), DisplayName = "Анна Мельник", State = TeacherInviteState.Pending };
        var ours = invitable with { ProfileId = Guid.NewGuid(), DisplayName = "Марія Бондар", State = TeacherInviteState.Ours };
        invites.SearchAsync(_tenant, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([invitable, ours, pending]));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[name=leader-invite-head]")));

        cut.Find("button[name=leader-invite-head]").Click();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".lis-row").Count));
        Assert.Single(cut.FindAll("button[name=leader-invite-teacher]"));                           // only the invitable one has a button
        Assert.Equal(2, cut.FindAll("[name=leader-invite-state]").Count);                             // «запрошено · чекає» and «веде у вас» have none
        Assert.Contains("хатха", cut.Find(".lis-caption").TextContent);
        Assert.DoesNotContain("заняття", cut.Find(".lis").TextContent);                               // no «веде N занять» (D52-N7)
    }

    // #13028: the owner who also teaches was listed in their own search, and the press was refused.
    [Fact]
    public void InviteTeacher_DoesNotOfferTheSignedInPersonToThemselves()
    {
        Returns();
        var invites = InviteClient();
        var me = Invitable("Оксана Галаєнко");
        invites.SearchAsync(_tenant, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([me, Invitable("Олена Дмитренко")]));
        AddAuthorization().SetAuthorized("owner").SetClaims(new System.Security.Claims.Claim("platform_actor_id", me.ActorId.ToString()));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[name=leader-invite-head]")));

        cut.Find("button[name=leader-invite-head]").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".lis-row")));
        Assert.DoesNotContain("Оксана Галаєнко", cut.Find(".lis").TextContent);
    }

    // #13028: a refusal stands under the whole list, so it takes the focus and the sheet scrolls to it.
    [Fact]
    public void InviteTeacher_ARefusal_IsShownAndBroughtIntoView()
    {
        Returns();
        var invites = InviteClient();
        invites.SearchAsync(_tenant, Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([Invitable("Олена Дмитренко")]));
        invites.InviteAsync(_tenant, Arg.Any<CollaborationParty>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("practitioner.collaboration_already_exists")));
        var cut = RenderBody();
        cut.WaitForAssertion(() => cut.Find("button[name=leader-invite-head]").Click());

        cut.WaitForAssertion(() => cut.Find("button[name=leader-invite-teacher]").Click());

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".lis-message[role=alert]")));
        cut.WaitForAssertion(() => JSInterop.VerifyFocusAsyncInvoke());
    }

    [Fact]
    public void InviteTeacher_Invite_CallsTheClientWithTheProfile_AndTheRowWaitsAtOnce()
    {
        Returns();
        var invites = InviteClient();
        var row = Invitable("Олена Дмитренко");
        invites.SearchAsync(_tenant, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([row]));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[name=leader-invite-head]")));
        cut.Find("button[name=leader-invite-head]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button[name=leader-invite-teacher]")));

        cut.Find("button[name=leader-invite-teacher]").Click();

        cut.WaitForAssertion(() => invites.Received(1).InviteAsync(_tenant, Arg.Any<CollaborationParty>(), row.ProfileId, row.ActorId, Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button[name=leader-invite-teacher]")));    // the button is gone …
        Assert.Single(cut.FindAll("[name=leader-invite-state]"));                                         // … and the row says it waits
    }

    [Fact]
    public void InviteTeacher_ADomainRefusal_IsShown_AndTheRowKeepsItsButton()
    {
        Returns();
        var invites = InviteClient();
        var row = Invitable("Олена Дмитренко");
        invites.SearchAsync(_tenant, Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([row]));
        invites.InviteAsync(_tenant, Arg.Any<CollaborationParty>(), row.ProfileId, row.ActorId, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("practitioner.collaboration_already_exists"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button[name=leader-invite-head]")));
        cut.Find("button[name=leader-invite-head]").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button[name=leader-invite-teacher]")));

        cut.Find("button[name=leader-invite-teacher]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".lis-message")));
        Assert.Single(cut.FindAll("button[name=leader-invite-teacher]"));                                 // the refusal changed nothing on the row
    }

    [Fact]
    public void AnInvitedTeacher_IsARowOfTeachers_WithTheirCardThatWithdrawsTheInvitation()
    {
        Returns(Leader("Maria", Guid.NewGuid()));
        var invites = Substitute.For<ILeaderInviteClient>();
        var invitedRow = new TeacherInviteRow(Guid.NewGuid(), Guid.NewGuid(), "Анна Мельник", null, ["хатха"], "Київ", TeacherInviteState.Pending, Guid.NewGuid(), new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero));
        invites.GetInvitedAsync(_tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<TeacherInviteRow>>([invitedRow]));
        Services.AddSingleton(invites);
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[name=leader-invited-open]")));
        Assert.Equal("Teachers · 2", cut.Find(".ld-eyebrow").QuerySelector("span")!.TextContent.Trim());              // the teacher and the invited one are two of «Викладачі»

        cut.Find("button[name=leader-invited-open]").Click();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fpa-key[aria-label='Withdraw the invitation']")));
        cut.WaitForElement(".fpa-key[aria-label='Withdraw the invitation']").Click();

        cut.WaitForAssertion(() => invites.Received(1).WithdrawAsync(invitedRow.CollaborationId!.Value, Arg.Any<CollaborationParty>(), Arg.Any<CancellationToken>()));
    }
}
