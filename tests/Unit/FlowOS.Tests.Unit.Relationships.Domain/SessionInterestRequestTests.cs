using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class SessionInterestRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly RequestedWindow Tomorrow = new(Now.AddDays(1));

    private static PlatformActorId AnActor() => PlatformActorId.New();

    private static SessionInterestRequest AnOpenRequest() =>
        SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note: null, studioHint: null, Now);

    // D52-X63q (5), #12147 layer 15 — a booking on a told class ends the «Шукаю» request and keeps the class as its answer.
    [Fact]
    public void CloseByBooking_EndsASeekRequest_AndKeepsTheClass()
    {
        var request = SessionInterestRequest.Seek(AnActor(), null, new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, null, Now);
        var session = Guid.NewGuid();

        request.CloseByBooking(session, Now.AddDays(1));

        Assert.Equal(RequestStatus.ClassBooked, request.Status);
        Assert.Equal(session, request.LinkedSessionId);
        Assert.Equal(session, Assert.Single(request.DomainEvents.OfType<SessionInterestBooked>()).SessionId);
        Assert.Throws<InvalidOperationException>(() => request.CloseByBooking(Guid.NewGuid(), Now.AddDays(2)));
    }

    // D52-X63q (5), X63v (2): the teacher's «Підтвердити» on a request with no date creates nothing — it stays open and counted.
    [Fact]
    public void Acknowledge_OnADatelessRequest_KeepsItOpen_AndIsAnswerableOnce()
    {
        var teacher = AnActor();
        var request = SessionInterestRequest.Seek(AnActor(), teacher, new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, null, Now);

        request.Acknowledge(Now.AddDays(1));

        Assert.Equal(RequestStatus.Open, request.Status);
        Assert.Equal(Now.AddDays(1), request.AcknowledgedAtUtc);
        Assert.Single(request.DomainEvents.OfType<SessionInterestAcknowledged>());
        Assert.Throws<InvalidOperationException>(() => request.Acknowledge(Now.AddDays(2)));
        Assert.Throws<InvalidOperationException>(() => request.Decline(Now.AddDays(2)));
        var session = Guid.NewGuid();
        request.LinkSession(session, Now.AddDays(2));
        Assert.Equal(RequestStatus.Open, request.Status);
        Assert.Equal(session, request.LinkedSessionId);
        Assert.Throws<InvalidOperationException>(() => request.LinkSession(Guid.NewGuid(), Now.AddDays(2)));
        request.CloseByBooking(Guid.NewGuid(), Now.AddDays(3));
        Assert.Equal(RequestStatus.ClassBooked, request.Status);
    }

    [Fact]
    public void Acknowledge_OnADatedRequest_StillResolvesIt()
    {
        var request = AnOpenRequest();

        request.Acknowledge(Now);

        Assert.Equal(RequestStatus.Acknowledged, request.Status);
        Assert.Null(request.AcknowledgedAtUtc);
    }

    [Fact]
    public void CloseByBooking_RefusesADatedRequest() =>
        Assert.Throws<InvalidOperationException>(() => AnOpenRequest().CloseByBooking(Guid.NewGuid(), Now));

    [Fact]
    public void Request_OpensRequestAndRaisesRequested()
    {
        var student = AnActor();
        var practitioner = AnActor();
        var studio = new TenantId(Guid.NewGuid());

        var request = SessionInterestRequest.Request(student, practitioner, Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, "  evenings  ", studio, Now);

        Assert.Equal(RequestStatus.Open, request.Status);
        Assert.Equal(student, request.ActorId);
        Assert.Equal(practitioner, request.PractitionerId);
        Assert.Equal("evenings", request.Note);
        Assert.Equal(studio.Value, request.StudioHintId);
        Assert.Null(request.ResolvedAtUtc);
        var evt = Assert.Single(request.DomainEvents.OfType<SessionInterestRequested>());
        Assert.Equal(request.Id, evt.RequestId);
        Assert.Equal(student, evt.StudentId);
        Assert.Equal(practitioner, evt.PractitionerId);
        Assert.Equal(Tomorrow, evt.Window);
        Assert.Equal(studio.Value, evt.StudioHintId);
    }

    [Theory]
    [InlineData(SessionFormat.Individual)]
    [InlineData(SessionFormat.Group)]
    public void Request_CarriesTheChosenFormat_OnTheAggregateAndTheEvent(SessionFormat format)
    {
        var request = SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), format, note: null, studioHint: null, Now);

        Assert.Equal(format, request.Format);
        Assert.Equal(format, Assert.Single(request.DomainEvents.OfType<SessionInterestRequested>()).Format);
    }

    // OptionPicker reads default(TValue) as "nothing chosen", so no real format may be the default value.
    [Fact]
    public void NoFormat_IsTheDefaultEnumValue() =>
        Assert.DoesNotContain(default, Enum.GetValues<SessionFormat>());

    [Fact]
    public void Request_WhitespaceNote_IsStoredAsNoNote()
    {
        var request = SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, "   ", studioHint: null, Now);

        Assert.Null(request.Note);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void Request_WindowNotStrictlyInTheFuture_Throws(int offsetMinutes)
    {
        var window = new RequestedWindow(Now.AddMinutes(offsetMinutes));

        var ex = Assert.Throws<InvalidOperationException>(
            () => SessionInterestRequest.Request(AnActor(), AnActor(), window, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note: null, studioHint: null, Now));
        Assert.Equal("relationships.window_already_past", ex.Message);
    }

    // #6232 — the bound is on the TRIMMED note, so surrounding whitespace never counts against it.
    [Fact]
    public void Request_NoteAtTheLimit_IsAccepted_EvenWithSurroundingWhitespace()
    {
        var note = "  " + new string('a', SessionInterestRequest.MaxNoteLength) + "  ";

        var request = SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note, studioHint: null, Now);

        Assert.Equal(SessionInterestRequest.MaxNoteLength, request.Note!.Length);
    }

    [Fact]
    public void Request_NoteOverTheLimit_Throws()
    {
        var note = new string('a', SessionInterestRequest.MaxNoteLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note, studioHint: null, Now));

        Assert.Equal("relationships.interest_note_too_long", ex.Message);
    }

    [Fact]
    public void Request_CarriesTheDisciplineTrimmed_IntoTheAggregateAndItsEvent()
    {
        var request = SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note: null, studioHint: null, Now, discipline: "  Yin ");

        Assert.Equal("Yin", request.Discipline);
        Assert.Equal("Yin", Assert.IsType<SessionInterestRequested>(Assert.Single(request.DomainEvents)).Discipline);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Request_WithABlankDiscipline_HoldsNone(string? discipline)
    {
        var request = SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note: null, studioHint: null, Now, discipline);

        Assert.Null(request.Discipline);
    }

    [Fact]
    public void Request_DisciplineOverItsColumn_Throws()
    {
        var discipline = new string('a', SessionInterestRequest.MaxDisciplineLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            SessionInterestRequest.Request(AnActor(), AnActor(), Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note: null, studioHint: null, Now, discipline));

        Assert.Equal("relationships.interest_discipline_unknown", ex.Message);
    }

    [Fact]
    public void Request_ToSelf_Throws()
    {
        var actor = AnActor();

        var ex = Assert.Throws<InvalidOperationException>(
            () => SessionInterestRequest.Request(actor, actor, Tomorrow, new SeekWhen(SeekDays.Monday, PartsOfDay.None, new TimeOnly(19, 0)), SessionInterestRequest.DefaultFormat, note: null, studioHint: null, Now));
        Assert.Equal("relationships.self_request_forbidden", ex.Message);
    }

    [Fact]
    public void Acknowledge_FromOpen_ResolvesAndRaisesEvent()
    {
        var request = AnOpenRequest();
        var at = Now.AddHours(1);

        request.Acknowledge(at);

        Assert.Equal(RequestStatus.Acknowledged, request.Status);
        Assert.Equal(at, request.ResolvedAtUtc);
        Assert.Single(request.DomainEvents.OfType<SessionInterestAcknowledged>());
    }

    [Fact]
    public void Decline_FromOpen_ResolvesAndRaisesEvent()
    {
        var request = AnOpenRequest();

        request.Decline(Now.AddHours(1));

        Assert.Equal(RequestStatus.Declined, request.Status);
        Assert.Single(request.DomainEvents.OfType<SessionInterestDeclined>());
    }

    [Fact]
    public void Withdraw_FromOpen_ResolvesAndRaisesEvent()
    {
        var request = AnOpenRequest();

        request.Withdraw(Now.AddHours(1));

        Assert.Equal(RequestStatus.Withdrawn, request.Status);
        Assert.Single(request.DomainEvents.OfType<SessionInterestWithdrawn>());
    }

    [Fact]
    public void Expire_FromOpenOnceThirtyDaysHavePassed_ResolvesAndRaisesEvent()
    {
        var request = AnOpenRequest();

        request.Expire(Now + SessionInterestRequest.ExpiresAfter);

        Assert.Equal(RequestStatus.Expired, request.Status);
        Assert.Single(request.DomainEvents.OfType<SessionInterestExpired>());
    }

    [Fact]
    public void Expire_AfterTheWindowButBeforeThirtyDays_ThrowsAndStaysOpen()
    {
        var request = AnOpenRequest();

        var ex = Assert.Throws<InvalidOperationException>(() => request.Expire(Now + SessionInterestRequest.ExpiresAfter - TimeSpan.FromTicks(1)));

        Assert.Equal("relationships.interest_request_not_yet_expirable", ex.Message);
        Assert.Equal(RequestStatus.Open, request.Status);
        Assert.Empty(request.DomainEvents.OfType<SessionInterestExpired>());
    }

    [Fact]
    public void IsDue_OnlyForAnOpenRequestThirtyDaysOld()
    {
        var request = AnOpenRequest();

        Assert.False(request.IsDue(Tomorrow.StartsAt.AddDays(1)));
        Assert.True(request.IsDue(Now + SessionInterestRequest.ExpiresAfter));

        request.Withdraw(Now.AddHours(1));
        Assert.False(request.IsDue(Now + SessionInterestRequest.ExpiresAfter));
    }

    private static SessionInterestRequest AnAcknowledgedRequest()
    {
        var request = AnOpenRequest();
        request.Acknowledge(Now.AddHours(1));
        return request;
    }

    [Fact]
    public void LinkSession_OnAnAcknowledgedRequest_RecordsTheSessionAndRaisesLinked()
    {
        var request = AnAcknowledgedRequest();
        var session = Guid.NewGuid();
        var at = Now.AddHours(2);

        request.LinkSession(session, at);

        Assert.Equal(session, request.LinkedSessionId);
        Assert.Equal(RequestStatus.Acknowledged, request.Status);
        var evt = Assert.Single(request.DomainEvents.OfType<SessionInterestLinked>());
        Assert.Equal(request.Id, evt.RequestId);
        Assert.Equal(request.StudentId, evt.StudentId);
        Assert.Equal(request.PractitionerId, evt.PractitionerId);
        Assert.Equal(session, evt.SessionId);
        Assert.Equal(at, evt.OccurredAtUtc);
    }

    [Theory]
    [InlineData(Transition.Decline)]
    [InlineData(Transition.Withdraw)]
    [InlineData(Transition.Expire)]
    public void LinkSession_OnAnyOtherResolution_IsRefused(Transition resolution)
    {
        var request = AnOpenRequest();
        Apply(request, resolution);

        var ex = Assert.Throws<InvalidOperationException>(() => request.LinkSession(Guid.NewGuid(), Now.AddHours(2)));

        Assert.Equal("relationships.interest_request_not_acknowledged", ex.Message);
        Assert.Null(request.LinkedSessionId);
        Assert.Empty(request.DomainEvents.OfType<SessionInterestLinked>());
    }

    [Fact]
    public void LinkSession_OnAnOpenRequest_IsRefused()
    {
        var request = AnOpenRequest();

        var ex = Assert.Throws<InvalidOperationException>(() => request.LinkSession(Guid.NewGuid(), Now.AddHours(2)));

        Assert.Equal("relationships.interest_request_not_acknowledged", ex.Message);
    }

    [Fact]
    public void LinkSession_AGivenSecondTime_IsRefusedAndKeepsTheFirstSession()
    {
        var request = AnAcknowledgedRequest();
        var first = Guid.NewGuid();
        request.LinkSession(first, Now.AddHours(2));

        var ex = Assert.Throws<InvalidOperationException>(() => request.LinkSession(Guid.NewGuid(), Now.AddHours(3)));

        Assert.Equal("relationships.interest_request_already_linked", ex.Message);
        Assert.Equal(first, request.LinkedSessionId);
        Assert.Single(request.DomainEvents.OfType<SessionInterestLinked>());
    }

    [Fact]
    public void LinkSession_WithAnEmptyId_IsRefused()
    {
        var request = AnAcknowledgedRequest();

        var ex = Assert.Throws<InvalidOperationException>(() => request.LinkSession(Guid.Empty, Now.AddHours(2)));

        Assert.Equal("relationships.linked_session_required", ex.Message);
        Assert.Null(request.LinkedSessionId);
    }

    public enum Transition
    {
        Acknowledge,
        Decline,
        Withdraw,
        Expire,
    }

    private static void Apply(SessionInterestRequest request, Transition transition)
    {
        switch (transition)
        {
            case Transition.Acknowledge: request.Acknowledge(Now.AddHours(1)); break;
            case Transition.Decline: request.Decline(Now.AddHours(1)); break;
            case Transition.Withdraw: request.Withdraw(Now.AddHours(1)); break;
            case Transition.Expire: request.Expire(Now + SessionInterestRequest.ExpiresAfter); break;
        }
    }

    // Every transition from every non-Open status: 4 resolutions × 4 follow-ups.
    [Theory]
    [InlineData(Transition.Acknowledge)]
    [InlineData(Transition.Decline)]
    [InlineData(Transition.Withdraw)]
    [InlineData(Transition.Expire)]
    public void AnyTransition_FromANonOpenStatus_Throws(Transition resolution)
    {
        foreach (var next in Enum.GetValues<Transition>())
        {
            var request = AnOpenRequest();
            Apply(request, resolution);
            var statusBefore = request.Status;
            var eventsBefore = request.DomainEvents.Count;

            var ex = Assert.Throws<InvalidOperationException>(() => Apply(request, next));

            Assert.Equal("relationships.interest_request_not_open", ex.Message);
            Assert.Equal(statusBefore, request.Status);
            Assert.Equal(eventsBefore, request.DomainEvents.Count);
        }
    }
}
