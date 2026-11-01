using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class TeacherStudentInvitationHandlerTests
{
    private const string Contact = "+380501234567";

    private readonly FakeTeacherStudentInvitationRepository _invitations = new();
    private readonly FakeEdgeRepository _edges = new();

    private InviteStudentAsTeacherHandler Invite => new(_invitations);
    private AcceptTeacherStudentInvitationHandler Accept => new(_invitations, _edges);

    [Fact]
    public async Task Invite_ForAStudiolessTeacher_IssuesALink()
    {
        var token = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(PlatformActorId.New(), "Оля", Contact), CancellationToken.None);

        Assert.False(string.IsNullOrEmpty(token.Value));
        Assert.Single(_invitations.Invitations);
    }

    [Fact]
    public async Task Invite_SameContactTwice_ReturnsTheSameLiveLink()
    {
        var teacher = PlatformActorId.New();

        var first = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(teacher, "Оля", Contact), CancellationToken.None);
        var second = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(teacher, "Оля", "+38 050 123 45 67"), CancellationToken.None);

        Assert.Equal(first, second);
        Assert.Single(_invitations.Invitations);
    }

    [Fact]
    public async Task Invite_SameContactFromAnotherTeacher_IsASeparateInvitation()
    {
        var first = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(PlatformActorId.New(), "Оля", Contact), CancellationToken.None);
        var second = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(PlatformActorId.New(), "Оля", Contact), CancellationToken.None);

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Accept_SpendsTheTokenAndOpensTheEdgeInOneSave()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var token = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(teacher, "Оля", Contact), CancellationToken.None);
        var savesBefore = _invitations.SaveChangesCallCount;

        var resolvedTeacher = await Accept.HandleAsync(new AcceptTeacherStudentInvitationCommand(token, student), CancellationToken.None);

        Assert.Equal(teacher, resolvedTeacher);
        Assert.NotNull(await _edges.FindTeacherEdgeAsync(teacher, student, CancellationToken.None));
        Assert.Equal(savesBefore + 1, _invitations.SaveChangesCallCount);
        Assert.Equal(0, _edges.SaveChangesCallCount);
    }

    [Fact]
    public async Task Accept_WhenTheEdgeAlreadyExists_LeavesItAlone()
    {
        var teacher = PlatformActorId.New();
        var student = PlatformActorId.New();
        var existing = TeacherStudentEdge.Open(teacher, student);
        existing.RevokeChannel();
        await _edges.AddTeacherEdgeAsync(existing, CancellationToken.None);
        var token = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(teacher, "Оля", Contact), CancellationToken.None);

        await Accept.HandleAsync(new AcceptTeacherStudentInvitationCommand(token, student), CancellationToken.None);

        Assert.False((await _edges.FindTeacherEdgeAsync(teacher, student, CancellationToken.None))!.IsChannelOpen);
    }

    [Fact]
    public async Task Accept_ByTheTeacher_ThrowsAndOpensNoEdge()
    {
        var teacher = PlatformActorId.New();
        var token = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(teacher, "Оля", Contact), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Accept.HandleAsync(new AcceptTeacherStudentInvitationCommand(token, teacher), CancellationToken.None));

        Assert.Empty(await _edges.GetStudentsForTeacherAsync(teacher, CancellationToken.None));
    }

    [Fact]
    public async Task Accept_UnknownToken_Throws()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Accept.HandleAsync(new AcceptTeacherStudentInvitationCommand(new("nope"), PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("relationships.invitation_not_found", ex.Message);
    }

    [Fact]
    public async Task Revoke_ByAnotherTeacher_ReadsAsNotFound()
    {
        var owner = PlatformActorId.New();
        await Invite.HandleAsync(new InviteStudentAsTeacherCommand(owner, "Оля", Contact), CancellationToken.None);
        var id = _invitations.Invitations[0].Id;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new RevokeTeacherStudentInvitationHandler(_invitations)
                .HandleAsync(new RevokeTeacherStudentInvitationCommand(PlatformActorId.New(), id), CancellationToken.None));

        Assert.Equal("relationships.invitation_not_found", ex.Message);
        Assert.Equal(FlowOS.Modules.Relationships.Domain.ValueObjects.TeacherStudentInvitationStatus.Pending, _invitations.Invitations[0].Status);
    }

    [Fact]
    public async Task PendingList_ShowsOnlyTheCallersInvitations_AndDropsRevoked()
    {
        var mine = PlatformActorId.New();
        await Invite.HandleAsync(new InviteStudentAsTeacherCommand(mine, "Оля", Contact), CancellationToken.None);
        await Invite.HandleAsync(new InviteStudentAsTeacherCommand(mine, "Ліна", "lina@example.com"), CancellationToken.None);
        await Invite.HandleAsync(new InviteStudentAsTeacherCommand(PlatformActorId.New(), "Чужа", "x@example.com"), CancellationToken.None);
        var list = new GetPendingStudentInvitationsForTeacherHandler(_invitations);

        Assert.Equal(2, (await list.HandleAsync(new GetPendingStudentInvitationsForTeacherQuery(mine), CancellationToken.None)).Count);

        var first = (await list.HandleAsync(new GetPendingStudentInvitationsForTeacherQuery(mine), CancellationToken.None))[0];
        await new RevokeTeacherStudentInvitationHandler(_invitations)
            .HandleAsync(new RevokeTeacherStudentInvitationCommand(mine, first.Id), CancellationToken.None);

        Assert.Single(await list.HandleAsync(new GetPendingStudentInvitationsForTeacherQuery(mine), CancellationToken.None));
    }

    [Fact]
    public async Task Preview_ReportsEachState()
    {
        var teacher = PlatformActorId.New();
        var token = await Invite.HandleAsync(new InviteStudentAsTeacherCommand(teacher, "Оля", Contact), CancellationToken.None);
        var preview = new PreviewTeacherStudentInvitationHandler(_invitations);

        var live = await preview.HandleAsync(new PreviewTeacherStudentInvitationQuery(token), CancellationToken.None);
        Assert.Equal(TeacherInvitationPreviewState.Acceptable, live.State);
        Assert.Equal("Оля", live.InviteeName);
        Assert.NotNull(live.ExpiresAt);

        Assert.Equal(TeacherInvitationPreviewState.NotFound,
            (await preview.HandleAsync(new PreviewTeacherStudentInvitationQuery(new("nope")), CancellationToken.None)).State);

        await Accept.HandleAsync(new AcceptTeacherStudentInvitationCommand(token, PlatformActorId.New()), CancellationToken.None);
        Assert.Equal(TeacherInvitationPreviewState.Accepted,
            (await preview.HandleAsync(new PreviewTeacherStudentInvitationQuery(token), CancellationToken.None)).State);
    }
}
