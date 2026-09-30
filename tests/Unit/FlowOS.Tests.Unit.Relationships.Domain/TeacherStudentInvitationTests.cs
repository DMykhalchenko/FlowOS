using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class TeacherStudentInvitationTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 30, 9, 0, 0, TimeSpan.Zero);

    private static TeacherStudentInvitation NewInvitation(PlatformActorId? teacher = null)
        => TeacherStudentInvitation.Issue(teacher ?? PlatformActorId.New(), "Оля", "+380 50 123 45 67", Now);

    [Fact]
    public void Issue_NormalizesContactAndExpiresAfterFourteenDays()
    {
        var invitation = NewInvitation();

        Assert.Equal("+380501234567", invitation.Contact);
        Assert.Equal(Now.AddDays(14), invitation.ExpiresAt);
        Assert.IsType<TeacherStudentInvited>(Assert.Single(invitation.DomainEvents));
    }

    [Fact]
    public void Issue_AcceptsAnEmailContact()
    {
        var invitation = TeacherStudentInvitation.Issue(PlatformActorId.New(), "Оля", " Olya@Example.COM ", Now);

        Assert.Equal("olya@example.com", invitation.Contact);
    }

    [Theory]
    [InlineData(null, "+380501234567", "relationships.invitee_name_required")]
    [InlineData("  ", "+380501234567", "relationships.invitee_name_required")]
    [InlineData("Оля", null, "relationships.invitee_contact_required")]
    [InlineData("Оля", "not-a-contact", "relationships.invitee_contact_invalid")]
    public void Issue_RejectsMissingOrInvalidInput(string? name, string? contact, string key)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TeacherStudentInvitation.Issue(PlatformActorId.New(), name, contact, Now));

        Assert.Equal(key, ex.Message);
    }

    [Fact]
    public void Issue_RejectsATooLongName()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => TeacherStudentInvitation.Issue(PlatformActorId.New(), new string('я', TeacherStudentInvitation.MaxNameLength + 1), "+380501234567", Now));

        Assert.Equal("relationships.invitee_name_too_long", ex.Message);
    }

    [Fact]
    public void Events_NeverCarryNameOrContact()
    {
        var invitation = NewInvitation();
        invitation.Accept(PlatformActorId.New(), Now);

        var payload = string.Join(' ', invitation.DomainEvents.Select(e => e.ToString()));
        Assert.DoesNotContain("Оля", payload);
        Assert.DoesNotContain("380501234567", payload);
    }

    [Fact]
    public void Accept_ScrubsPersonalDataAndRecordsWho()
    {
        var invitation = NewInvitation();
        var student = PlatformActorId.New();

        invitation.Accept(student, Now.AddDays(1));

        Assert.Null(invitation.InviteeName);
        Assert.Null(invitation.Contact);
        Assert.Equal(student, invitation.AcceptedBy);
        Assert.IsType<TeacherStudentInvitationAccepted>(invitation.DomainEvents.Last());
    }

    [Fact]
    public void Accept_ByTheSameActorTwice_IsIdempotent()
    {
        var invitation = NewInvitation();
        var student = PlatformActorId.New();
        invitation.Accept(student, Now);

        invitation.Accept(student, Now);

        Assert.Equal(2, invitation.DomainEvents.Count);
    }

    [Fact]
    public void Accept_ByAnotherActor_AfterAccepted_Throws()
    {
        var invitation = NewInvitation();
        invitation.Accept(PlatformActorId.New(), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Accept(PlatformActorId.New(), Now));

        Assert.Equal("relationships.invitation_already_accepted", ex.Message);
    }

    [Fact]
    public void Accept_ByTheTeacher_ThrowsAndDoesNotSpendTheToken()
    {
        var teacher = PlatformActorId.New();
        var invitation = NewInvitation(teacher);

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Accept(teacher, Now));

        Assert.Equal("relationships.self_edge_forbidden", ex.Message);
        Assert.True(invitation.CanBeAccepted(Now));
    }

    [Fact]
    public void Accept_WhenExpired_Throws()
    {
        var invitation = NewInvitation();

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Accept(PlatformActorId.New(), Now.AddDays(14)));

        Assert.Equal("relationships.invitation_expired", ex.Message);
    }

    [Fact]
    public void Accept_WhenRevoked_Throws()
    {
        var invitation = NewInvitation();
        invitation.Revoke(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Accept(PlatformActorId.New(), Now));

        Assert.Equal("relationships.invitation_revoked", ex.Message);
    }

    [Fact]
    public void Revoke_ScrubsAndIsIdempotent_ButNotAfterAccept()
    {
        var invitation = NewInvitation();
        invitation.Revoke(Now);
        invitation.Revoke(Now);

        Assert.Null(invitation.Contact);
        Assert.Single(invitation.DomainEvents.OfType<TeacherStudentInvitationRevoked>());

        var accepted = NewInvitation();
        accepted.Accept(PlatformActorId.New(), Now);
        Assert.Throws<InvalidOperationException>(() => accepted.Revoke(Now));
    }
}
