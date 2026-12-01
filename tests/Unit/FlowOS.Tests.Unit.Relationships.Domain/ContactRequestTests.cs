using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// DEC-422 (#11042, D52-V3) — the aggregate's own rules. The rules over several requests (one open per pair, the latest declined one of the pair) are the handler's.
public sealed class ContactRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly PlatformActorId Admin = PlatformActorId.New();
    private static readonly ContactAskerRef Space = ContactAskerRef.Space(Guid.NewGuid());

    private static ContactRequest Open(string? reason = "Хочемо повідомити про зміну розкладу") =>
        ContactRequest.Ask(Space, Admin, Student, reason, Now);

    [Fact]
    public void Ask_CreatesAnOpenRequest_OwnedByThePersonAsked_AndRaisesTheEvent()
    {
        var request = Open();

        Assert.Equal(ContactRequestStatus.Open, request.Status);
        Assert.Equal(Student, request.ActorId);
        Assert.Equal(Space, request.Asker);
        Assert.Equal(Admin, request.RequestedBy);
        Assert.Equal(Now, request.RequestedAtUtc);
        Assert.Null(request.AnsweredAtUtc);

        var raised = Assert.IsType<ContactAsked>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.Id, raised.RequestId);
        Assert.Equal(Student, raised.StudentId);
        Assert.Equal(Space, raised.Asker);
        Assert.Equal("Хочемо повідомити про зміну розкладу", raised.Reason);
    }

    [Fact]
    public void Ask_TrimsTheReason_AndTreatsBlankAsNone()
    {
        Assert.Equal("до справи", Open("  до справи  ").Reason);
        Assert.Null(Open("   ").Reason);
        Assert.Null(Open(null).Reason);
    }

    [Fact]
    public void Ask_RefusesAReasonOverTheLimit_AndAcceptsOneAtIt()
    {
        Assert.Equal(ContactRequest.MaxReasonLength, Open(new string('я', ContactRequest.MaxReasonLength)).Reason!.Length);

        var ex = Assert.Throws<InvalidOperationException>(() => Open(new string('я', ContactRequest.MaxReasonLength + 1)));
        Assert.Equal("relationships.contact_ask_reason_too_long", ex.Message);
    }

    [Fact]
    public void Ask_RefusesAskingYourself_AsTheOneWhoPressed_AndAsATeacherWhoIsThePerson()
    {
        var pressedByThePerson = Assert.Throws<InvalidOperationException>(() => ContactRequest.Ask(Space, Student, Student, null, Now));
        Assert.Equal("relationships.contact_ask_self_forbidden", pressedByThePerson.Message);

        var teacherIsThePerson = Assert.Throws<InvalidOperationException>(
            () => ContactRequest.Ask(ContactAskerRef.Teacher(Student.Value), Admin, Student, null, Now));
        Assert.Equal("relationships.contact_ask_self_forbidden", teacherIsThePerson.Message);
    }

    [Fact]
    public void ContactAskerRef_RefusesAnEmptyId()
    {
        Assert.Equal("relationships.contact_asker_invalid", Assert.Throws<InvalidOperationException>(() => ContactAskerRef.Space(Guid.Empty)).Message);
        Assert.Equal("relationships.contact_asker_invalid", Assert.Throws<InvalidOperationException>(() => ContactAskerRef.Teacher(Guid.Empty)).Message);
    }

    [Fact]
    public void ContactAskerRef_IsThePair_SoASpaceAndATeacherOfTheSameIdAreNotEqual()
    {
        var id = Guid.NewGuid();

        Assert.NotEqual(ContactAskerRef.Space(id), ContactAskerRef.Teacher(id));
        Assert.Equal(ContactAskerRef.Space(id), ContactAskerRef.Space(id));
    }

    [Fact]
    public void Open_RecordsTheAnswer_AndRaisesTheEventWithTheChosenChannels()
    {
        var request = Open();
        request.ClearDomainEvents();
        var answered = Now.AddHours(3);

        request.Open(phone: true, email: false, answered);

        Assert.Equal(ContactRequestStatus.Opened, request.Status);
        Assert.Equal(answered, request.AnsweredAtUtc);
        var raised = Assert.IsType<ContactAskOpened>(Assert.Single(request.DomainEvents));
        Assert.True(raised.OpensPhone);
        Assert.False(raised.OpensEmail);
        Assert.Equal(Space, raised.Asker);
    }

    [Fact]
    public void Open_NeedsAtLeastOneChannel()
    {
        var request = Open();

        var ex = Assert.Throws<InvalidOperationException>(() => request.Open(phone: false, email: false, Now));

        Assert.Equal("relationships.contact_ask_channel_required", ex.Message);
        Assert.Equal(ContactRequestStatus.Open, request.Status);
    }

    [Fact]
    public void Decline_RecordsTheAnswer_AndRaisesTheEvent()
    {
        var request = Open();
        request.ClearDomainEvents();
        var answered = Now.AddDays(1);

        request.Decline(answered);

        Assert.Equal(ContactRequestStatus.Declined, request.Status);
        Assert.Equal(answered, request.AnsweredAtUtc);
        Assert.IsType<ContactAskDeclined>(Assert.Single(request.DomainEvents));
    }

    [Fact]
    public void AnAnsweredRequest_CannotBeAnsweredAgain_EitherWay()
    {
        var opened = Open();
        opened.Open(phone: true, email: true, Now);
        var declined = Open();
        declined.Decline(Now);

        foreach (var answered in new[] { opened, declined })
        {
            Assert.Equal("relationships.contact_ask_not_open", Assert.Throws<InvalidOperationException>(() => answered.Open(true, false, Now)).Message);
            Assert.Equal("relationships.contact_ask_not_open", Assert.Throws<InvalidOperationException>(() => answered.Decline(Now)).Message);
        }
    }

    // DEC-422 item 5: counted from the answer time of the latest declined request. The boundary is on both sides, and the control is the case with nothing declined: the rule must be able to say no AND yes.
    [Fact]
    public void EnsureMayAsk_RefusesInsideThirtyDaysOfTheDecline_AndAllowsAtThirty()
    {
        var declined = Now;

        var justInside = Assert.Throws<InvalidOperationException>(
            () => ContactRequest.EnsureMayAsk(declined, declined + ContactRequest.WaitAfterDecline - TimeSpan.FromMinutes(1)));
        Assert.Equal("relationships.contact_ask_cooldown", justInside.Message);

        ContactRequest.EnsureMayAsk(declined, declined + ContactRequest.WaitAfterDecline);
        ContactRequest.EnsureMayAsk(declined, declined + ContactRequest.WaitAfterDecline + TimeSpan.FromDays(1));
    }

    [Fact]
    public void EnsureMayAsk_AllowsAskingWhenNothingWasDeclined()
    {
        ContactRequest.EnsureMayAsk(null, Now);
    }

    [Fact]
    public void WaitAfterDecline_IsThirtyDays() => Assert.Equal(TimeSpan.FromDays(30), ContactRequest.WaitAfterDecline);

    [Fact]
    public void AnonymiseRequester_ForgetsWhoPressedAndTheReason_ButKeepsTheRequestAndItsAsker()
    {
        var request = Open();

        request.AnonymiseRequester();

        Assert.NotEqual(Admin, request.RequestedBy);
        Assert.Null(request.Reason);
        Assert.Equal(Space, request.Asker);
        Assert.Equal(Student, request.ActorId);
        Assert.Equal(ContactRequestStatus.Open, request.Status);
    }

    // A teacher asks as themself: the asker IS the person who pressed, so the erased teacher's id would stay on the row as AskerId. It is replaced too — and a space's id, which is not a person's, stays (the test above).
    [Fact]
    public void AnonymiseRequester_ForATeacherAsker_AlsoForgetsTheirIdAsTheAsker()
    {
        var teacher = PlatformActorId.New();
        var request = ContactRequest.Ask(ContactAskerRef.Teacher(teacher.Value), teacher, Student, "причина", Now);

        request.AnonymiseRequester();

        Assert.NotEqual(teacher.Value, request.AskerId);
        Assert.Equal(ContactAskerKind.Teacher, request.AskerKind);
        Assert.NotEqual(teacher, request.RequestedBy);
        Assert.Null(request.Reason);
        Assert.Equal(Student, request.ActorId);
    }

    [Fact]
    public void AnonymiseRequester_GivesEachRowItsOwnPlaceholder()
    {
        var first = Open();
        var second = Open();

        first.AnonymiseRequester();
        second.AnonymiseRequester();

        Assert.NotEqual(first.RequestedBy, second.RequestedBy);
    }

    // The numbers are stored by name and the index filters on them: pin them so a reordering shows up here.
    [Fact]
    public void TheStatusNumbers_AreWrittenOutAndAppendOnly()
    {
        Assert.Equal(0, (int)ContactRequestStatus.Open);
        Assert.Equal(1, (int)ContactRequestStatus.Opened);
        Assert.Equal(2, (int)ContactRequestStatus.Declined);
        Assert.Equal(0, (int)ContactAskerKind.Space);
        Assert.Equal(1, (int)ContactAskerKind.Teacher);
    }

    // DEC-422 item 10 (owner, D52-X7a): an ask nobody answered lapses after thirty days — a state of its own, not a decline.
    [Fact]
    public void IsDue_OnlyForAnOpenRequest_FromTheThirtiethDay()
    {
        var request = Open();

        Assert.False(request.IsDue(Now + ContactRequest.ExpiresAfter - TimeSpan.FromMinutes(1)));
        Assert.True(request.IsDue(Now + ContactRequest.ExpiresAfter));

        request.Decline(Now.AddDays(1));
        Assert.False(request.IsDue(Now + ContactRequest.ExpiresAfter + TimeSpan.FromDays(5)));
    }

    [Fact]
    public void Expire_MovesAnOpenRequestToExpired_RecordsNoAnswer_AndRaisesTheEvent()
    {
        var request = Open();
        request.ClearDomainEvents();

        request.Expire(Now + ContactRequest.ExpiresAfter);

        Assert.Equal(ContactRequestStatus.Expired, request.Status);
        Assert.Null(request.AnsweredAtUtc);
        var raised = Assert.IsType<ContactAskExpired>(Assert.Single(request.DomainEvents));
        Assert.Equal(request.Id, raised.RequestId);
        Assert.Equal(Student, raised.StudentId);
        Assert.Equal(Space, raised.Asker);
    }

    [Theory]
    [InlineData("opened")]
    [InlineData("declined")]
    [InlineData("expired")]
    public void Expire_RefusesARequestThatIsNotOpen(string answered)
    {
        var request = Open();
        switch (answered)
        {
            case "opened": request.Open(phone: true, email: false, Now); break;
            case "declined": request.Decline(Now); break;
            default: request.Expire(Now + ContactRequest.ExpiresAfter); break;
        }

        var error = Assert.Throws<InvalidOperationException>(() => request.Expire(Now + ContactRequest.ExpiresAfter));
        Assert.Equal("relationships.contact_ask_not_open", error.Message);
    }

    [Fact]
    public void AnExpiredRequest_CannotBeAnswered()
    {
        var request = Open();
        request.Expire(Now + ContactRequest.ExpiresAfter);

        Assert.Equal("relationships.contact_ask_not_open", Assert.Throws<InvalidOperationException>(() => request.Decline(Now + ContactRequest.ExpiresAfter)).Message);
        Assert.Equal("relationships.contact_ask_not_open", Assert.Throws<InvalidOperationException>(() => request.Open(true, false, Now + ContactRequest.ExpiresAfter)).Message);
    }
}
