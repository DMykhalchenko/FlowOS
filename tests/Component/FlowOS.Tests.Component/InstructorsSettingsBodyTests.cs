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

    public InstructorsSettingsBodyTests()
    {
        Services.AddSingleton(_collaborations);
        Services.AddSingleton(_client);
        Services.AddSingleton(_invitations);
        _invitations.GetPendingTargetsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
    }

    private static StudioLeaderDto Leader(
        string name, Guid? linkedActorId = null, string? avatarUrl = null, int future = 0, bool onPage = false, params string[] disciplines) =>
        new(Guid.NewGuid(), name, linkedActorId, avatarUrl, null, onPage, future, disciplines);

    private void Returns(params StudioLeaderDto[] leaders) =>
        _client.GetLeadersAsync(_tenant, Arg.Any<CancellationToken>()).Returns(leaders);

    private IRenderedComponent<InstructorsSettingsBody> RenderBody() =>
        Render<InstructorsSettingsBody>(p => p.Add(c => c.Tenant, _tenant));

    private static List<string> Groups(IRenderedComponent<InstructorsSettingsBody> cut) =>
        cut.FindAll(".ld-eyebrow").Select(e => e.QuerySelector("span")!.TextContent).ToList();

    [Fact]
    public void EmptyRoster_ShowsOneSentence_AndTheAddButton()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ld-empty")));
        Assert.Empty(cut.FindAll(".ld-group"));
        Assert.NotNull(cut.Find("button.ld-add"));
    }

    [Fact]
    public void TeachersAndInstructors_AreSplitIntoTwoGroups_WithTheirCounts()
    {
        Returns(Leader("Maria", Guid.NewGuid()), Leader("Ostap"), Leader("Iryna"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-group").Count));
        Assert.Equal(["Teachers", "Instructors"], Groups(cut));
        var counts = cut.FindAll(".ld-eyebrow").Select(e => e.QuerySelectorAll("span")[1].TextContent).ToList();
        Assert.Equal(["1", "2"], counts);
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

    private static void Open(IRenderedComponent<InstructorsSettingsBody> cut, string name) =>
        cut.FindAll(".ld-row").Single(r => r.QuerySelector(".ld-name")!.TextContent == name).QuerySelector("button.ld-main")!.Click();

    [Fact]
    public void ARow_OpensTheLeadersSheet_WithTheNameAndPhoneToEdit()
    {
        var ostap = Leader("Ostap") with { Phone = "+380671234567" };
        Returns(ostap);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        Open(cut, "Ostap");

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
        Open(cut, "Ostap");
        cut.WaitForElement(".ls-sheet");

        cut.Find("input[name=leader-name]").Change("Ostap H.");
        cut.Find("input[name=leader-phone]").Change("+380671112233");
        cut.Find("button[name=leader-save]").Click();

        cut.WaitForAssertion(() => _client.Received(1).UpdateAsync(_tenant, ostap.Id, "Ostap H.", "+380671112233", Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ls-sheet")));
        _client.Received(2).GetLeadersAsync(_tenant, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ATeacherSheet_IsReadOnly_NoFieldsNoSaveNoInvite()
    {
        Returns(Leader("Maria", Guid.NewGuid()));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        Open(cut, "Maria");

        cut.WaitForElement(".ls-sheet");
        Assert.Contains("Teacher · has an account", cut.Find(".ls-sheet").TextContent);
        Assert.Empty(cut.FindAll("input[name=leader-name]"));
        Assert.Empty(cut.FindAll("button[name=leader-save]"));
        Assert.Empty(cut.FindAll("button[name=leader-invite]"));
    }

    [Fact]
    public void TheShowSwitch_WritesThroughTheClient()
    {
        var ostap = Leader("Ostap");
        Returns(ostap);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));
        Open(cut, "Ostap");
        cut.WaitForElement(".ls-sheet");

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
        cut.WaitForElement(".ls-sheet");

        cut.Find("button[name=leader-invite]").Click();

        cut.WaitForAssertion(() => Assert.EndsWith("/invite/tok123", cut.Find(".ls-link-url").TextContent));
        Assert.Contains("SMS is not set up", cut.Find(".ls-link-note").TextContent);
        Assert.Equal(cut.Find(".ls-link-url").TextContent, cut.Find("button[name=leader-copy-link]").GetAttribute("data-copy"));
    }

    [Fact]
    public void TheAddButton_OpensTheCreateSheet_AndCreatesWithNameAndPhone()
    {
        Returns();
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("button.ld-add")));

        cut.Find("button.ld-add").Click();
        cut.WaitForElement(".ls-sheet");
        cut.Find("input[name=leader-name]").Change("Sofia");
        cut.Find("input[name=leader-phone]").Change("+380501112233");
        cut.Find("button[name=leader-save]").Click();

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
        Open(cut, "Ostap");
        cut.WaitForElement(".ls-sheet");

        cut.Find("button[name=leader-save]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ls-message")));
        Assert.NotEmpty(cut.FindAll(".ls-sheet"));
    }

    private void OpenRemoval(IRenderedComponent<InstructorsSettingsBody> cut, string name)
    {
        Open(cut, name);
        cut.WaitForElement(".ls-sheet");
        cut.Find("button[name=leader-remove-open]").Click();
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
        Assert.Equal("Replace on 2 classes", cut.Find("button[name=leader-replace]").TextContent.Trim());
        Assert.Empty(cut.FindAll("button[name=leader-remove]"));
    }

    [Fact]
    public void Replace_HandsTheClassesToTheChosenInstructor_ThenTheMainKeyIsRemove_AndArchives()
    {
        var ostap = Leader("Ostap", future: 2);
        var iryna = Leader("Iryna", disciplines: ["yoga"]);
        _client.GetLeadersAsync(_tenant, Arg.Any<CancellationToken>()).Returns(
            [ostap, iryna],
            [ostap with { FutureClasses = 0 }, iryna with { FutureClasses = 2 }],
            [ostap with { FutureClasses = 0 }, iryna with { FutureClasses = 2 }]);
        _client.ReplaceFutureClassesAsync(_tenant, ostap.Id, iryna.Id, Arg.Any<CancellationToken>()).Returns(2);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ld-row").Count));
        OpenRemoval(cut, "Ostap");

        cut.Find("button[name=leader-replace]").Click();
        cut.WaitForElement(".lr-list");
        Assert.Single(cut.FindAll("button[name=leader-replace-with]"));
        cut.Find("button[name=leader-replace-with]").Click();

        cut.WaitForAssertion(() => _client.Received(1).ReplaceFutureClassesAsync(_tenant, ostap.Id, iryna.Id, Arg.Any<CancellationToken>()));
        cut.WaitForElement("button[name=leader-remove]").Click();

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

        cut.Find("button[name=leader-replace]").Click();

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
        cut.Find("button[name=leader-remove]").Click();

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

        cut.Find("button[name=leader-remove]").Click();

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

        cut.Find("button[name=leader-remove-back]").Click();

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
            .AddChildContent<InstructorsSettingsBody>(b => b.Add(c => c.Tenant, _tenant)));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ld-row")));

        cut.Find("button.ld-main").Click();
        cut.WaitForElement(".ls-sheet");
        Assert.Empty(cut.FindAll("button[name=leader-save]"));
        cut.Find("button[name=leader-remove-open]").Click();
        cut.WaitForElement(".lr-sheet");

        Assert.True(cut.Find("button[name=leader-remove]").HasAttribute("disabled"));
        cut.FindAll(".lr-sheet .opt-chip").First().Click();
        cut.Find("button[name=leader-remove]").Click();

        cut.WaitForAssertion(() => _collaborations.Received(1).EndAsync(
            CollaborationId.From(collaborationId), Arg.Any<string>(), Arg.Any<CollaborationParty>(), Arg.Any<CancellationToken>()));
    }
}
