using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.People;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #6950 — «Люди», the teacher lens. These pin the contract the spec states: filters re-query the server with the
// right shape, a row's menu draws only the actions the server listed, a destructive action confirms inside the
// same sheet, and a row changes only after the command succeeded.
public sealed class PeopleSettingsBodyTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Since = new(2025, 8, 12, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Last = new(2026, 8, 20, 0, 0, 0, TimeSpan.Zero);

    private readonly FakePeopleClient _client = new();

    public PeopleSettingsBodyTests()
    {
        Services.AddSingleton<IPeopleClient>(_client);
    }

    [Fact]
    public void NoClients_RendersTheClientsEmptyState()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("No clients yet", Text(cut)));
    }

    [Fact]
    public void FilterLabels_CarryTheServerCounts()
    {
        _client.Counts = new PeopleCountsDto(Clients: 14, Students: 6, Followers: 31, Hidden: 2, Blocked: 1);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("Clients 14", text);
            Assert.Contains("Students 6", text);
            Assert.Contains("Followers 31", text);
        });

        // The state counts live behind the filter key (#7154): one control in the slot at a time.
        cut.Find(".ppl-filter-key").Click();
        var state = Text(cut);
        Assert.Contains("Hidden 2", state);
        Assert.Contains("Blocked 1", state);
    }

    [Fact]
    public void NamedRow_ShowsItsNameRelationAndDates_AndNoContactData()
    {
        _client.Rows = [Row("Оксана К.", PersonRelation.Client, actions: [PersonAction.Hide])];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("Оксана К.", text);
            Assert.Contains("Client", text);
            Assert.Contains("12 Aug 2025", text);
            Assert.Contains("20 Aug 2026", text);
        });
    }

    [Fact]
    public void UnlabelledChainClient_FallsBackToContactsSince()
    {
        _client.Rows = [Row(string.Empty, PersonRelation.Client, actCount: 3, actions: [PersonAction.Hide])];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("3 contacts since", Text(cut)));
    }

    [Fact]
    public void NamelessFollower_IsUnknown_NotABlankRow()
    {
        _client.Rows = [Row(string.Empty, PersonRelation.Follower, actions: [PersonAction.BlockFollower])];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Unknown", Text(cut)));
    }

    [Fact]
    public void Indicators_AreWords_NotColourAlone()
    {
        _client.Rows =
        [
            Row("Ігор П.", PersonRelation.Client | PersonRelation.Student, hidden: true, channelOpen: true, actions: [PersonAction.Show]),
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("You can reach them", text);
            Assert.Contains("Hidden", text);
            Assert.Contains("Client", text);
            Assert.Contains("Student", text);
        });
    }

    [Fact]
    public void ChoosingStudents_QueriesTheServerWithTheStudentsRelation()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(_client.Queries));

        cut.FindAll(".seg-item").First(b => b.TextContent.Contains("Students")).Click();

        cut.WaitForAssertion(() =>
        {
            var q = _client.Queries[^1];
            Assert.Equal(PeopleRelationFilter.Students, q.Relation);
            Assert.Equal(PeopleStateFilter.All, q.State);
            Assert.Equal(0, q.Skip);
        });
    }

    [Fact]
    public void ChoosingAState_LeavesTheRelationSegmentWithNothingSelected_AndTappingItReturnsToAll()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(_client.Queries));

        cut.Find(".ppl-filter-key").Click();
        cut.FindAll(".seg-item").First(b => b.TextContent.Contains("Blocked")).Click();
        cut.WaitForAssertion(() => Assert.Equal(PeopleStateFilter.Blocked, _client.Queries[^1].State));

        // Choosing a state closes the key's slot back to the relation axis, and the key is lit while it narrows.
        var key = cut.Find(".ppl-filter-key");
        Assert.Contains("is-narrowed", key.ClassList);
        Assert.Equal("false", key.GetAttribute("aria-expanded"));
        var relationGroup = Assert.Single(cut.FindAll("[role=radiogroup]"));
        Assert.DoesNotContain(relationGroup.QuerySelectorAll("[role=radio]"), b => b.GetAttribute("aria-checked") == "true");
        // #7124 — and its underline goes with the selection: parked under «Clients» it read as that relation being chosen
        // while the list held the hidden/blocked people of every relation.
        Assert.Contains("seg-none", relationGroup.ClassList);

        cut.FindAll(".seg-item").First(b => b.TextContent.Contains("Followers")).Click();
        cut.WaitForAssertion(() =>
        {
            Assert.Equal(PeopleStateFilter.All, _client.Queries[^1].State);
            Assert.Equal(PeopleRelationFilter.Followers, _client.Queries[^1].Relation);
        });
    }

    [Fact]
    public void ShowMore_AppearsOnlyWhileRowsRemain_AndAsksForTheNextPage()
    {
        _client.Rows = [Row("A", PersonRelation.Client, actions: [PersonAction.Hide])];
        _client.Total = 25;

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Show more", Text(cut)));

        cut.Find(".ppl-show-more").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _client.Queries[^1].Skip));
    }

    [Fact]
    public void RowWithNoActions_HasNoMenuTrigger()
    {
        _client.Rows = [Row("Марія С.", PersonRelation.Follower, actions: [])];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Марія С.", Text(cut)));
        Assert.Empty(cut.FindAll(".ppl-more"));
    }

    [Fact]
    public void Menu_OffersExactlyTheActionsTheServerListed()
    {
        _client.Rows = [Row("Оксана К.", PersonRelation.Client | PersonRelation.Follower, actions: [PersonAction.Hide, PersonAction.BlockFollower])];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-more")));
        cut.Find(".ppl-more").Click();

        cut.WaitForAssertion(() =>
        {
            var sheet = Text(cut);
            Assert.Contains("Block follower", sheet);
            Assert.DoesNotContain("Remove from students", sheet);
            Assert.DoesNotContain("Unblock", sheet);
        });
    }

    [Fact]
    public void Hide_RunsImmediately_WithoutAConfirm_ThenReloads()
    {
        var person = new PlatformActorId(Guid.NewGuid());
        _client.Rows = [Row("Оксана К.", PersonRelation.Client, id: person, actions: [PersonAction.Hide])];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-more")));
        cut.Find(".ppl-more").Click();
        var loadsBefore = _client.Queries.Count;

        cut.WaitForAssertion(() => cut.Find(".ppl-acts button.flow-button").Click());

        cut.WaitForAssertion(() =>
        {
            Assert.Single(_client.Actions);
            Assert.Equal((person, PersonAction.Hide), _client.Actions[0]);
            Assert.True(_client.Queries.Count > loadsBefore);
        });
    }

    [Fact]
    public void BlockFollower_ConfirmsInTheSameRegion_AndNothingRunsUntilConfirmed()
    {
        var person = new PlatformActorId(Guid.NewGuid());
        _client.Rows = [Row("Марія С.", PersonRelation.Follower, id: person, actions: [PersonAction.BlockFollower])];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-more")));
        cut.Find(".ppl-more").Click();
        cut.WaitForAssertion(() => cut.Find(".ppl-acts button.flow-button").Click());

        cut.WaitForAssertion(() => Assert.Contains("Block this follower?", Text(cut)));
        Assert.Empty(_client.Actions);
        Assert.Single(cut.FindAll(".ppl-acts"));

        cut.FindAll(".ppl-confirm-row button").Last().Click();

        cut.WaitForAssertion(() => Assert.Equal((person, PersonAction.BlockFollower), Assert.Single(_client.Actions)));
    }

    [Fact]
    public void CancellingTheConfirm_RunsNothing()
    {
        _client.Rows = [Row("Марія С.", PersonRelation.Follower, actions: [PersonAction.BlockFollower])];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-more")));
        cut.Find(".ppl-more").Click();
        cut.WaitForAssertion(() => cut.Find(".ppl-acts button.flow-button").Click());
        cut.WaitForAssertion(() => Assert.Contains("Block this follower?", Text(cut)));

        cut.FindAll(".ppl-confirm-row button").First().Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("Block this follower?", Text(cut)));
        Assert.Empty(_client.Actions);
    }

    [Fact]
    public void ActionFailure_ShowsTheLocalisedMessage_NotTheKey()
    {
        _client.Rows = [Row("Оксана К.", PersonRelation.Student, actions: [PersonAction.SeverStudent])];
        _client.FailWith = new InvalidOperationException("relationships.edge_not_found");

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-more")));
        cut.Find(".ppl-more").Click();
        cut.WaitForAssertion(() => cut.Find(".ppl-acts button.flow-button").Click());
        cut.WaitForAssertion(() => cut.FindAll(".ppl-confirm-row button").Last().Click());

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("This student is no longer in your list.", text);
            Assert.DoesNotContain("relationships.edge_not_found", text);
        });
    }

    // ---- #7154: the teacher lens ---------------------------------------------------------------------------

    [Fact]
    public void FilterRow_ShowsOneControlAtATime_TheKeyOpensTheStateControlInTheSameSlot()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(_client.Queries));

        var group = Assert.Single(cut.FindAll("[role=radiogroup]"));
        Assert.Equal("Who", group.GetAttribute("aria-label"));
        Assert.Equal("false", cut.Find(".ppl-filter-key").GetAttribute("aria-expanded"));

        cut.Find(".ppl-filter-key").Click();

        group = Assert.Single(cut.FindAll("[role=radiogroup]"));
        Assert.Equal("State", group.GetAttribute("aria-label"));
        Assert.Equal("true", cut.Find(".ppl-filter-key").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void FilterKey_IsNotLit_UntilAStateNarrowsTheList()
    {
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Single(_client.Queries));

        Assert.DoesNotContain("is-narrowed", cut.Find(".ppl-filter-key").ClassList);
    }

    [Fact]
    public void SpaceLens_HasNoFilterKey_BecauseItHasNoStateToOpen()
    {
        var cut = RenderBody(PeopleLens.Space);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=radiogroup]")));
        Assert.Empty(cut.FindAll(".ppl-filter-key"));
    }

    [Fact]
    public void AssistRows_SitAboveTheList_NotBelowIt()
    {
        _client.Rows = [Row("Оксана К.", PersonRelation.Client, actions: [PersonAction.Hide])];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ppl-list")));

        // Document order: the assist rows precede the list.
        var order = cut.FindAll(".ppl-links, .ppl-list").Select(e => e.ClassList.Contains("ppl-links") ? "links" : "list").ToList();
        Assert.Equal(["links", "list"], order);
    }

    [Fact]
    public void Row_DrawsThePersonsAvatar_AndFallsBackToTheIconWithout()
    {
        _client.Rows =
        [
            Row("З фото", PersonRelation.Client, avatarUrl: "/media/a.jpg", actions: [PersonAction.Hide]),
            Row("Без фото", PersonRelation.Client, actions: [PersonAction.Hide]),
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ppl-item").Count));
        var items = cut.FindAll(".ppl-item");
        Assert.Equal("/media/a.jpg", items[0].QuerySelector(".asr-av-img")!.GetAttribute("src"));
        Assert.Null(items[1].QuerySelector(".asr-av-img"));
        Assert.Equal("Б", items[1].QuerySelector(".asr-av-initial")!.TextContent);
    }

    [Fact]
    public void Row_WithNoPicture_ShowsTheFirstLetterOfTheName_ANamelessRowKeepsTheIcon()
    {
        _client.Rows =
        [
            Row("оксана К.", PersonRelation.Client, actions: [PersonAction.Hide]),
            Row(string.Empty, PersonRelation.Client, actions: [PersonAction.Hide]),
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ppl-item").Count));
        var items = cut.FindAll(".ppl-item");
        Assert.Equal("О", items[0].QuerySelector(".asr-av-initial")!.TextContent);
        Assert.Null(items[1].QuerySelector(".asr-av-initial"));
        Assert.NotNull(items[1].QuerySelector(".asr-av svg"));
    }

    [Fact]
    public void SinceLine_NamesTheStart_AndTheLastActOnlyWhenItIsAnotherDay()
    {
        _client.Rows =
        [
            Row("Інша дата", PersonRelation.Client, actions: [PersonAction.Hide]),
            Row("Той самий день", PersonRelation.Client, last: Since, actions: [PersonAction.Hide]),
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ppl-since").Count));
        var lines = cut.FindAll(".ppl-since").Select(e => e.TextContent.Trim().Replace('\u00A0', ' ')).ToList();
        Assert.Equal("With you since 12 Aug 2025 · last 20 Aug 2026", lines[0]);
        Assert.Equal("With you since 12 Aug 2025", lines[1]);
    }

    [Fact]
    public void Badges_CarryRelationStateAndChannel_AsWords()
    {
        _client.Rows = [Row("Ігор П.", PersonRelation.Client | PersonRelation.Student, blocked: true, channelOpen: true, actions: [PersonAction.Show])];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var badges = cut.FindAll(".ppl-badge.ctxbadge").Select(b => b.TextContent.Trim()).ToList();
            Assert.Equal(["Client", "Student", "You can reach them", "Blocked"], badges);
        });
    }

    [Fact]
    public void RowActions_OpenInPlaceUnderTheRow_OneAtATime_WithAriaExpanded()
    {
        _client.Rows =
        [
            Row("Перша", PersonRelation.Client, actions: [PersonAction.Hide]),
            Row("Друга", PersonRelation.Client, actions: [PersonAction.Hide]),
        ];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".ppl-more").Count));

        cut.FindAll(".ppl-more")[0].Click();
        var acts = Assert.Single(cut.FindAll(".ppl-acts"));
        Assert.Equal("true", cut.FindAll(".ppl-more")[0].GetAttribute("aria-expanded"));
        Assert.Equal(acts.Id, cut.FindAll(".ppl-more")[0].GetAttribute("aria-controls"));
        Assert.Same(cut.FindAll(".ppl-item")[0], acts.ParentElement);

        cut.FindAll(".ppl-more")[1].Click();
        acts = Assert.Single(cut.FindAll(".ppl-acts"));
        Assert.Same(cut.FindAll(".ppl-item")[1], acts.ParentElement);
        Assert.Equal("false", cut.FindAll(".ppl-more")[0].GetAttribute("aria-expanded"));

        cut.FindAll(".ppl-more")[1].Click();
        Assert.Empty(cut.FindAll(".ppl-acts"));
        Assert.Empty(cut.FindAll("[role=dialog]"));
    }

    // ---- the student lens ------------------------------------------------------------------------------------

    [Fact]
    public void StudentLens_HasNoFilterRowAndNoCounters_TeachersOnly()
    {
        _client.Counts = new PeopleCountsDto(0, 0, 3, 0, 1, Teachers: 2);
        _client.Rows = [Row("Анна Л.", PersonRelation.TeacherWithChannel, actions: [PersonAction.RevokeChannel])];

        var cut = RenderBody(PeopleLens.Student);

        cut.WaitForAssertion(() => Assert.Contains("Анна Л.", Text(cut)));
        var text = Text(cut);
        Assert.All(cut.FindAll(".seg-item"), b => Assert.NotNull(b.Closest(".tcc-consent")));
        Assert.DoesNotContain("Followers", text);
        Assert.DoesNotContain("Blocked", text);
        Assert.DoesNotContain("Teachers 2", text);
        Assert.DoesNotContain("Clients", text);
        Assert.DoesNotContain("Students", text);
        Assert.DoesNotContain("Hidden", text);
        Assert.DoesNotContain("Invite a student", text);
    }

    [Fact]
    public void StudentLens_RowMenu_OffersOnlyCloseChannel()
    {
        _client.Rows = [Row("Анна Л.", PersonRelation.TeacherWithChannel, actions: [PersonAction.RevokeChannel])];

        var cut = RenderBody(PeopleLens.Student);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-more")));
        cut.Find(".ppl-more").Click();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-acts button.flow-button")));
    }

    [Fact]
    public void StudentLens_Empty_IsOneShortLine_WithNoExplanation()
    {
        var cut = RenderBody(PeopleLens.Student);

        cut.WaitForAssertion(() => Assert.Contains("No teachers you have a link with", Text(cut)));
        Assert.Empty(cut.FindAll(".ppl-empty-hint"));
        Assert.Empty(cut.FindAll(".ppl-caption"));
    }

    [Fact]
    public void StudentLens_TeacherWithPhoto_ShowsThePhoto_AndOneWithoutKeepsTheIcon()
    {
        _client.Rows =
        [
            Row("Анна Л.", PersonRelation.TeacherWithChannel, channelOpen: true, avatarUrl: "/avatars/anna.jpg"),
            Row("Денис В.", PersonRelation.TeacherWithChannel, channelOpen: true),
        ];

        var cut = RenderBody(PeopleLens.Student);

        cut.WaitForAssertion(() => Assert.Equal("/avatars/anna.jpg", cut.Find("img.asr-av-img").GetAttribute("src")));
        Assert.Single(cut.FindAll("img.asr-av-img"));
        Assert.Equal(2, cut.FindAll(".asr-av").Count);
    }

    [Fact]
    public void StudentLens_TeacherList_IsCaptioned()
    {
        _client.Rows = [Row("Анна Л.", PersonRelation.TeacherWithChannel, channelOpen: true, actions: [PersonAction.RevokeChannel])];

        var cut = RenderBody(PeopleLens.Student);

        cut.WaitForAssertion(() => Assert.Equal("Teachers you have a link with", cut.Find(".ppl-caption").TextContent.Trim()));
    }

    [Fact]
    public void StudentLens_TeacherCard_CarriesTheChannelIndicator_AndNoRelationLine()
    {
        _client.Rows = [Row("Анна Л.", PersonRelation.TeacherWithChannel, channelOpen: true, actions: [PersonAction.RevokeChannel])];

        var cut = RenderBody(PeopleLens.Student);

        cut.WaitForAssertion(() => Assert.Equal("Can write to you", cut.Find(".ppl-ch").TextContent.Trim()));
        Assert.DoesNotContain("Teacher ·", Text(cut));
        Assert.Single(cut.FindAll(".ppl-more"));
    }

    [Fact]
    public void StudentLens_StartsOnTeachers_AndQueriesWithThatRelation()
    {
        var cut = RenderBody(PeopleLens.Student);

        cut.WaitForAssertion(() => Assert.Equal(PeopleRelationFilter.Teachers, Assert.Single(_client.Queries).Relation));
    }

    [Fact]
    public void StudentLens_HasTheContactConsentAboveTheList()
    {
        var cut = RenderBody(PeopleLens.Student);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tcc-consent")));
    }

    [Fact]
    public void TeacherLens_HasNoContactConsent()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("No clients yet", Text(cut)));
        Assert.Empty(cut.FindAll(".tcc-consent"));
    }

    [Fact]
    public void StudentLens_CloseChannel_ConfirmsInTheSameRegion_ThenRunsTheStudentAction()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        _client.Rows = [Row("Анна Л.", PersonRelation.TeacherWithChannel, id: teacher, actions: [PersonAction.RevokeChannel])];

        var cut = RenderBody(PeopleLens.Student);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ppl-more")));
        cut.Find(".ppl-more").Click();
        cut.WaitForAssertion(() => cut.Find(".ppl-acts button.flow-button").Click());

        cut.WaitForAssertion(() => Assert.Contains("Close access to your contacts?", Text(cut)));
        Assert.Empty(_client.StudentActions);

        cut.FindAll(".ppl-confirm-row button").Last().Click();

        cut.WaitForAssertion(() => Assert.Equal((teacher, PersonAction.RevokeChannel), Assert.Single(_client.StudentActions)));
        Assert.Empty(_client.Actions);
    }

    [Fact]
    public void SpaceLens_ListsClients_WithIndicatorsAndNoStateFilter()
    {
        var linked = new PlatformActorId(Guid.NewGuid());
        _client.Rows =
        [
            SpaceRow("Тетяна Б.", linked, actions: [PersonAction.Deactivate]),
            SpaceRow("Сергій Р.", default, unlinked: true, actions: [PersonAction.Deactivate]),
            SpaceRow("Ліна К.", new PlatformActorId(Guid.NewGuid()), inactive: true, actions: [PersonAction.Activate]),
        ];
        _client.Counts = new PeopleCountsDto(Clients: 3, Students: 0, Followers: 48, Hidden: 0, Blocked: 0);

        var cut = RenderBody(PeopleLens.Space);

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("Тетяна Б.", text);
            Assert.Contains("Not linked to an account", text);
            Assert.Contains("Inactive", text);
            Assert.Contains("Clients 3", text);
            Assert.Contains("Followers 48", text);
            Assert.DoesNotContain("Students", text);
            Assert.Empty(cut.FindAll(".ppl-state"));
            Assert.Empty(cut.FindAll(".ppl-links"));
        });
        Assert.Equal(PeopleLens.Space, _client.SpaceTenantQueries.Single().Lens);
    }

    [Fact]
    public void SpaceLens_Followers_IsACountOnly_NoRowsAndNoMenu()
    {
        _client.Rows = [SpaceRow("Тетяна Б.", default, actions: [PersonAction.Deactivate])];
        _client.Counts = new PeopleCountsDto(Clients: 1, Students: 0, Followers: 48, Hidden: 0, Blocked: 0);
        var cut = RenderBody(PeopleLens.Space);
        cut.WaitForAssertion(() => Assert.Contains("Тетяна Б.", Text(cut)));
        _client.Rows = [];

        cut.FindAll(".seg-item, [role=radio]").Last().Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("48", cut.Find(".ppl-count-only").TextContent);
            Assert.Empty(cut.FindAll(".ppl-more"));
        });
        Assert.Equal(PeopleRelationFilter.Followers, _client.SpaceTenantQueries.Last().Query.Relation);
    }

    [Fact]
    public void SpaceLens_DeactivateRunsFromTheRowMenu_KeyedByTheClientNotThePerson()
    {
        var clientId = Guid.NewGuid();
        _client.Rows = [SpaceRow("Сергій Р.", default, clientId: clientId, unlinked: true, actions: [PersonAction.Deactivate])];
        var cut = RenderBody(PeopleLens.Space);
        cut.WaitForAssertion(() => Assert.Contains("Сергій Р.", Text(cut)));

        cut.Find(".ppl-more").Click();
        cut.WaitForAssertion(() => Assert.Contains("Deactivate client", Text(cut)));
        cut.FindAll(".ppl-acts button").First(b => b.TextContent.Contains("Deactivate client")).Click();

        cut.WaitForAssertion(() => Assert.Equal((clientId, PersonAction.Deactivate), Assert.Single(_client.SpaceActions)));
        Assert.Empty(_client.Actions);
    }

    [Fact]
    public void SpaceLens_BlockClient_AsksForConfirmationBeforeActing()
    {
        var clientId = Guid.NewGuid();
        _client.Rows = [SpaceRow("Сергій Р.", default, clientId: clientId, unlinked: true, actions: [PersonAction.BlockClient])];
        var cut = RenderBody(PeopleLens.Space);
        cut.WaitForAssertion(() => Assert.Contains("Сергій Р.", Text(cut)));

        cut.Find(".ppl-more").Click();
        cut.FindAll(".ppl-acts button").First(b => b.TextContent.Contains("Block client")).Click();

        cut.WaitForAssertion(() => Assert.Contains("Block this client?", Text(cut)));
        Assert.Empty(_client.SpaceActions);
    }

    [Fact]
    public void SpaceLens_ErasedClient_IsUnknown_NotContactsSince()
    {
        _client.Rows = [SpaceRow(string.Empty, default)];

        var cut = RenderBody(PeopleLens.Space);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Unknown", Text(cut));
            Assert.DoesNotContain("contact", Text(cut), StringComparison.OrdinalIgnoreCase);
        });
    }

    private static PersonRowDto SpaceRow(
        string name, PlatformActorId actor, Guid? clientId = null, bool inactive = false, bool unlinked = false,
        IReadOnlyList<PersonAction>? actions = null) =>
        new(actor, name, AvatarUrl: null, PersonRelation.Client, false, false, false, Since, null, 0, actions ?? [],
            clientId ?? Guid.NewGuid(), inactive, unlinked);

    private static string Text(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        string.Concat(cut.Nodes.Select(n => n.TextContent)).Replace('\u00A0', ' ');

    private static PersonRowDto Row(
        string name, PersonRelation relations, PlatformActorId? id = null, bool hidden = false, bool blocked = false,
        bool channelOpen = false, int actCount = 14, IReadOnlyList<PersonAction>? actions = null, string? avatarUrl = null,
        DateTimeOffset? last = null) =>
        new(id ?? new PlatformActorId(Guid.NewGuid()), name, avatarUrl, relations, hidden, blocked, channelOpen,
            Since, last ?? Last, actCount, actions ?? []);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(PeopleLens lens = PeopleLens.Teacher)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PeopleSettingsBody>(c => c
                .Add(b => b.Lens, lens)
                .Add(b => b.Tenant, new TenantId(Guid.NewGuid()))));
    }

    private sealed class FakePeopleClient : IPeopleClient
    {
        public IReadOnlyList<PersonRowDto> Rows { get; set; } = [];
        public int? Total { get; set; }
        public PeopleCountsDto Counts { get; set; } = new(0, 0, 0, 0, 0);
        public List<PeopleQuery> Queries { get; } = [];
        public List<(PlatformActorId Person, PersonAction Action)> Actions { get; } = [];
        public List<(PlatformActorId Person, PersonAction Action)> StudentActions { get; } = [];
        public Exception? FailWith { get; set; }
        public List<(PeopleLens Lens, PeopleQuery Query)> SpaceTenantQueries { get; } = [];
        public List<(Guid ClientId, PersonAction Action)> SpaceActions { get; } = [];

        public Task<PeoplePageDto> GetSpacePeopleAsync(TenantId tenantId, PeopleQuery query, CancellationToken cancellationToken)
        {
            SpaceTenantQueries.Add((PeopleLens.Space, query));
            return Task.FromResult(new PeoplePageDto(Rows, Total ?? Rows.Count, Counts));
        }

        public Task ExecuteSpaceActionAsync(TenantId tenantId, Guid clientId, PersonAction action, CancellationToken cancellationToken)
        {
            SpaceActions.Add((clientId, action));
            return Task.CompletedTask;
        }

        public Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            return Task.FromResult(new PeoplePageDto(Rows, Total ?? Rows.Count, Counts));
        }

        public Task<PeoplePageDto> GetStudentPeopleAsync(PlatformActorId studentId, PeopleQuery query, CancellationToken cancellationToken)
            => GetTeacherPeopleAsync(studentId, query, cancellationToken);

        public Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken)
        {
            if (FailWith is not null) throw FailWith;
            Actions.Add((personId, action));
            return Task.CompletedTask;
        }

        public Task ExecuteStudentActionAsync(PlatformActorId studentId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken)
        {
            StudentActions.Add((personId, action));
            return Task.CompletedTask;
        }
    }
}
