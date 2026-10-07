using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.People;

namespace FlowOS.Tests.Component;

// #6950 — the composition rules of «Люди»: one row per person however many relations they hold, and the allowed
// action set derived from the relations — not from the UI. The aggregates stay untouched (PEOPLE-004).
public sealed class PeopleClientComposeTests
{
    private static readonly DateTimeOffset T1 = new(2025, 1, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset T2 = new(2026, 3, 2, 0, 0, 0, TimeSpan.Zero);

    private static PlatformActorId NewId() => new(Guid.NewGuid());

    private static ClientRelationshipSummary Client(PlatformActorId id, bool hidden = false) =>
        new(id, "Label", hidden, T2, T2, 3);

    [Fact]
    public void ClientWhoIsAlsoAStudentAndFollower_IsOneRowWithThreeRelations()
    {
        var p = NewId();

        var rows = PeopleClient.Compose([Client(p)], [new RecentStudentEdge(p, T1, true)], [p], []);

        var row = Assert.Single(rows);
        Assert.Equal(PersonRelation.Client | PersonRelation.Student | PersonRelation.Follower, row.Relations);
        Assert.True(row.ChannelOpen);
        // The earliest of the two sources is when the relationship began.
        Assert.Equal(T1, row.Since);
    }

    [Fact]
    public void ClientRow_OffersHideOrShow_FromItsHiddenFlag()
    {
        var visible = Assert.Single(PeopleClient.Compose([Client(NewId())], [], [], []));
        var hidden = Assert.Single(PeopleClient.Compose([Client(NewId(), hidden: true)], [], [], []));

        Assert.Equal([PersonAction.Hide], visible.Actions);
        Assert.Equal([PersonAction.Show], hidden.Actions);
        Assert.True(hidden.IsHidden);
    }

    [Fact]
    public void EdgeOnlyStudent_CannotBeHidden_OnlySevered()
    {
        var row = Assert.Single(PeopleClient.Compose([], [new RecentStudentEdge(NewId(), T1, true)], [], []));

        Assert.Equal([PersonAction.SeverStudent], row.Actions);
    }

    [Fact]
    public void Follower_OffersBlock_AndABlockedFollowerOffersUnblock()
    {
        var f = NewId();
        var open = Assert.Single(PeopleClient.Compose([], [], [f], []));
        var blocked = Assert.Single(PeopleClient.Compose([], [], [f], [f]));

        Assert.Equal([PersonAction.BlockFollower], open.Actions);
        Assert.Equal([PersonAction.UnblockFollower], blocked.Actions);
        Assert.True(blocked.IsBlocked);
    }

    // A blocked actor who later severed their FollowEdge has no follower relation left; the block alone must
    // still produce a row, or nothing would list it and it could never be unblocked.
    [Fact]
    public void BlockWithNoFollowEdge_StillYieldsARow_ThatCanBeUnblocked()
    {
        var gone = NewId();

        var row = Assert.Single(PeopleClient.Compose([], [], [], [gone]));

        Assert.Equal(PersonRelation.None, row.Relations);
        Assert.True(row.IsBlocked);
        Assert.Equal([PersonAction.UnblockFollower], row.Actions);
    }

    // ---- student lens ----------------------------------------------------------------------------------------

    [Fact]
    public void Student_TeacherWithChannel_OffersCloseChannel_AndNothingTeacherSided()
    {
        var row = Assert.Single(PeopleClient.ComposeStudent([NewId()]));

        Assert.Equal(PersonRelation.TeacherWithChannel, row.Relations);
        Assert.Equal([PersonAction.RevokeChannel], row.Actions);
        Assert.DoesNotContain(PersonAction.Hide, row.Actions);
        Assert.DoesNotContain(PersonAction.SeverStudent, row.Actions);
    }

    [Fact]
    public void Student_RepeatedTeacher_IsOneRow()
    {
        var t = NewId();

        Assert.Single(PeopleClient.ComposeStudent([t, t]));
    }

    [Fact]
    public void Student_NoTeachers_YieldsNoRows_NeverAFollowerOrBlockedRow()
    {
        Assert.Empty(PeopleClient.ComposeStudent([]));
    }

    [Fact]
    public void DistinctPeople_AreDistinctRows()
    {
        var rows = PeopleClient.Compose([Client(NewId()), Client(NewId())], [new RecentStudentEdge(NewId(), T1, false)], [NewId()], []);

        Assert.Equal(4, rows.Count);
    }

    private static ClientDto Crm(string status = "Active", Guid? actor = null, bool erased = false) =>
        new(Guid.NewGuid(), "Тетяна", "Бойко", "t@example.test", "+380500000000", status, true, erased,
            LinkedActorId: actor, RelationshipStartedAt: T1);

    [Fact]
    public void SpaceClient_IsKeyedByItsOwnId_AndCarriesNoContactData()
    {
        var dto = Crm();

        var row = Assert.Single(PeopleClient.ComposeSpace([dto]));

        Assert.Equal(dto.Id, row.Key);
        Assert.Equal("Тетяна Бойко", row.DisplayName);
        Assert.True(row.IsUnlinked);
        Assert.Equal(T1, row.Since);
        Assert.DoesNotContain("example.test", row.DisplayName);
    }

    [Fact]
    public void SpaceClient_WithALinkedAccount_TakesItsFace_AndAWalkInHasNone()
    {
        var actor = Guid.NewGuid();
        var faces = new Dictionary<Guid, string> { [actor] = "p.face" };

        var rows = PeopleClient.ComposeSpace([Crm(actor: actor), Crm()], faces: faces);

        Assert.Equal("/media/p.face", rows[0].AvatarUrl);
        Assert.Null(rows[1].AvatarUrl);
    }

    [Fact]
    public void SpaceClient_OffersDeactivateOrActivate_FromItsStatus()
    {
        var active = Assert.Single(PeopleClient.ComposeSpace([Crm("Active", Guid.NewGuid())]));
        var inactive = Assert.Single(PeopleClient.ComposeSpace([Crm("Inactive")]));

        Assert.Equal([PersonAction.Deactivate, PersonAction.BlockClient], active.Actions);
        Assert.False(active.IsUnlinked);
        Assert.Equal([PersonAction.Activate, PersonAction.BlockClient], inactive.Actions);
        Assert.True(inactive.IsInactive);
    }

    [Fact]
    public void SpaceClient_CarriesItsUsableMembership_WhenOneIsGiven()
    {
        var dto = Crm();
        var until = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        var memberships = new Dictionary<Guid, MembershipDto>
        {
            [dto.Id] = new(Guid.NewGuid(), dto.Id, "8 занять", 5, "Active", until.AddDays(-30), until),
        };

        var withPlan = Assert.Single(PeopleClient.ComposeSpace([dto], memberships));
        var without = Assert.Single(PeopleClient.ComposeSpace([Crm()], memberships));

        Assert.Equal("8 занять", withPlan.MembershipPlan);
        Assert.Equal(new DateOnly(2026, 11, 30), withPlan.MembershipUntil);
        Assert.Null(without.MembershipPlan);
    }

    [Fact]
    public void BlockedSpaceClient_OffersOnlyUnblock_ErasedOffersNothing()
    {
        var blocked = Assert.Single(PeopleClient.ComposeSpace([Crm("Blocked")]));
        var erased = Assert.Single(PeopleClient.ComposeSpace([Crm(erased: true)]));

        Assert.True(blocked.IsBlocked);
        Assert.Equal([PersonAction.UnblockClient], blocked.Actions);
        Assert.Empty(erased.Actions);
        Assert.Equal(string.Empty, erased.DisplayName);
    }
}
