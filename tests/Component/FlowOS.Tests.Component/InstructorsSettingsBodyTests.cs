using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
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

    public InstructorsSettingsBodyTests()
    {
        Services.AddSingleton(_client);
        Services.AddSingleton(_invitations);
        _invitations.GetPendingTargetsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(new HashSet<Guid>());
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
    public void EmptyRoster_ShowsOneSentence_AndTheAddLink()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ld-empty")));
        Assert.Empty(cut.FindAll(".ld-group"));
        Assert.Equal("/practitioner/instructors/new", cut.Find("a.ld-add").GetAttribute("href"));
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
}
