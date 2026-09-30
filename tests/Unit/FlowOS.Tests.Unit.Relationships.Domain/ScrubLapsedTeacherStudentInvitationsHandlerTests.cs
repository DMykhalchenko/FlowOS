using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #6664 — the retention sweep: a Pending invitation that lapsed past the grace period loses name and contact;
// live, recently-lapsed, accepted and revoked rows are untouched.
public sealed class ScrubLapsedTeacherStudentInvitationsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 9, 0, 0, TimeSpan.Zero);
    private const string Contact = "+380501234567";

    private readonly FakeTeacherStudentInvitationRepository _invitations = new();

    private ScrubLapsedTeacherStudentInvitationsHandler Handler() => new(_invitations);

    private TeacherStudentInvitation Seed(TimeSpan issuedAgo)
    {
        var invitation = TeacherStudentInvitation.Issue(PlatformActorId.New(), "Оля", Contact, Now - issuedAgo);
        _invitations.AddAsync(invitation, default);
        return invitation;
    }

    private static TimeSpan LapsedFor(TimeSpan sinceExpiry) => TeacherStudentInvitation.Lifetime + sinceExpiry;

    [Fact]
    public async Task ScrubsNameAndContact_OfAPendingInvitation_ExpiredPastRetention()
    {
        var lapsed = Seed(LapsedFor(TeacherStudentInvitation.ExpiredRetention + TimeSpan.FromHours(1)));

        var scrubbed = await Handler().HandleAsync(new ScrubLapsedTeacherStudentInvitationsCommand(Now), default);

        Assert.Equal(1, scrubbed);
        Assert.Null(lapsed.InviteeName);
        Assert.Null(lapsed.Contact);
        Assert.Equal(TeacherStudentInvitationStatus.Pending, lapsed.Status);
        Assert.Equal(1, _invitations.SaveChangesCallCount);
    }

    [Fact]
    public async Task LeavesALiveInvitationAlone()
    {
        var live = Seed(TimeSpan.FromDays(1));

        var scrubbed = await Handler().HandleAsync(new ScrubLapsedTeacherStudentInvitationsCommand(Now), default);

        Assert.Equal(0, scrubbed);
        Assert.Equal("Оля", live.InviteeName);
        Assert.NotNull(live.Contact);
        Assert.Equal(0, _invitations.SaveChangesCallCount);
    }

    [Fact]
    public async Task LeavesAnInvitation_ExpiredButStillInsideTheRetentionWindow()
    {
        var recent = Seed(LapsedFor(TimeSpan.FromDays(1)));

        var scrubbed = await Handler().HandleAsync(new ScrubLapsedTeacherStudentInvitationsCommand(Now), default);

        Assert.Equal(0, scrubbed);
        Assert.Equal("Оля", recent.InviteeName);
        Assert.NotNull(recent.Contact);
    }

    [Fact]
    public async Task LeavesAcceptedAndRevokedInvitationsAlone()
    {
        var accepted = Seed(TimeSpan.FromDays(2));
        accepted.Accept(PlatformActorId.New(), Now - TimeSpan.FromDays(1));
        var revoked = Seed(TimeSpan.FromDays(2));
        revoked.Revoke(Now - TimeSpan.FromDays(1));

        var scrubbed = await Handler().HandleAsync(
            new ScrubLapsedTeacherStudentInvitationsCommand(Now + TeacherStudentInvitation.Lifetime + TimeSpan.FromDays(30)), default);

        Assert.Equal(0, scrubbed);
        Assert.Equal(TeacherStudentInvitationStatus.Accepted, accepted.Status);
        Assert.Equal(TeacherStudentInvitationStatus.Revoked, revoked.Status);
    }

    [Fact]
    public async Task IsIdempotent_AScrubbedRowIsNotCountedAgain()
    {
        Seed(LapsedFor(TeacherStudentInvitation.ExpiredRetention + TimeSpan.FromHours(1)));
        var command = new ScrubLapsedTeacherStudentInvitationsCommand(Now);

        await Handler().HandleAsync(command, default);
        var second = await Handler().HandleAsync(command, default);

        Assert.Equal(0, second);
        Assert.Equal(1, _invitations.SaveChangesCallCount);
    }
}
