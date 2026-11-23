using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// DEC-422 (#11042) — the rules over several requests and over other aggregates: one open request per pair, the 30 days counted over the ASKER, «already open to this asker», and what «Відкрити» does to the person's switches and
// to the asking teacher's edge.
public sealed class ContactRequestHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Student = PlatformActorId.New();
    private static readonly PlatformActorId AdminOne = PlatformActorId.New();
    private static readonly PlatformActorId AdminTwo = PlatformActorId.New();
    private static readonly ContactAskerRef Space = ContactAskerRef.Space(Guid.NewGuid());
    private static readonly ContactAskerRef OtherSpace = ContactAskerRef.Space(Guid.NewGuid());

    private readonly FakeContactRequestRepository _requests = new();
    private readonly FakeStudentProfileRepository _profiles = new();
    private readonly FakeEdgeRepository _edges = new();

    private DateTimeOffset _now = Now;

    private TimeProvider Clock => new FixedClock(() => _now);

    private SendContactRequestHandler Send() => new(_requests, _profiles, _edges, Clock);

    private OpenContactRequestHandler Open() => new(_requests, _profiles, _edges, Clock);

    private DeclineContactRequestHandler Decline() => new(_requests, Clock);

    private GetContactAskStateHandler State() => new(_requests, Clock);

    // A person who has closed everything: the shape that can be asked.
    private async Task<StudentProfile> ClosedProfileAsync()
    {
        var profile = StudentProfile.Provision(Student, "Марія");
        foreach (var channel in new[] { TeacherContactDisclosureKind.Phone, TeacherContactDisclosureKind.Email })
            profile.SetContactShared(channel, shared: false, Now, withSpaces: true);
        await _profiles.AddAsync(profile, CancellationToken.None);
        return profile;
    }

    private Task<ContactRequestId> AskAsync(ContactAskerRef asker, PlatformActorId by, string? reason = null)
        => Send().HandleAsync(new SendContactRequestCommand(asker, by, Student, reason), CancellationToken.None);

    private static string Code(Exception ex) => ex.Message;

    [Fact]
    public async Task Send_CreatesTheOpenRequest_AndSavesIt()
    {
        await ClosedProfileAsync();

        var id = await AskAsync(Space, AdminOne, "Повідомимо про зміну розкладу");

        var row = Assert.Single(_requests.Rows);
        Assert.Equal(id, row.Id);
        Assert.Equal(ContactRequestStatus.Open, row.Status);
        Assert.Equal(Space, row.Asker);
        Assert.Equal(Now, row.RequestedAtUtc);
        Assert.Equal(1, _requests.SaveChangesCallCount);
    }

    [Fact]
    public async Task Send_RefusesASecondOpenRequestOfTheSameAskerToTheSamePerson()
    {
        await ClosedProfileAsync();
        await AskAsync(Space, AdminOne);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(Space, AdminTwo));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskAlreadyOpen, Code(ex));
        Assert.Single(_requests.Rows);
    }

    [Fact]
    public async Task Send_AllowsAnotherAsker_WhileTheFirstOneWaits()
    {
        await ClosedProfileAsync();
        await AskAsync(Space, AdminOne);

        await AskAsync(OtherSpace, AdminOne);

        Assert.Equal(2, _requests.Rows.Count);
    }

    // DEC-422 item 5: from the answer time of the latest declined request, counted over the ASKER — a second administrator of the same space must not step round it. Both sides of the boundary, and the other asker as the control.
    [Fact]
    public async Task Send_AfterADecline_WaitsThirtyDays_ForTheSameAsker_WhoeverPressesTheButton()
    {
        await ClosedProfileAsync();
        var first = await AskAsync(Space, AdminOne);
        await Decline().HandleAsync(new DeclineContactRequestCommand(first, Student), CancellationToken.None);

        _now = Now + ContactRequest.WaitAfterDecline - TimeSpan.FromMinutes(1);
        var byTheSameAdmin = await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(Space, AdminOne));
        var byAnotherAdmin = await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(Space, AdminTwo));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAskCooldown, Code(byTheSameAdmin));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAskCooldown, Code(byAnotherAdmin));

        await AskAsync(OtherSpace, AdminOne);

        _now = Now + ContactRequest.WaitAfterDecline;
        await AskAsync(Space, AdminTwo);
        Assert.Equal(3, _requests.Rows.Count);
    }

    [Fact]
    public async Task Send_ToASpace_RefusesWhenTheContactIsAlreadyOpenToSpaces()
    {
        var profile = StudentProfile.Provision(Student, "Марія");
        await _profiles.AddAsync(profile, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(Space, AdminOne));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAlreadyShared, Code(ex));
        Assert.Empty(_requests.Rows);
    }

    [Fact]
    public async Task Send_ToASpace_ForAPersonWithNoProfile_ReadsAsOpen_BecauseTheSpaceStillSeesTheRecordPhone()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(Space, AdminOne));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAlreadyShared, Code(ex));
    }

    [Fact]
    public async Task Send_FromATeacher_NeedsTheContactClosedTheWayThatTeacherReadsIt()
    {
        var teacher = PlatformActorId.New();
        var profile = await ClosedProfileAsync();
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(teacher, Student), CancellationToken.None);

        await AskAsync(ContactAskerRef.Teacher(teacher.Value), teacher);
        Assert.Single(_requests.Rows);

        // Another teacher with an open edge reads the phone once the person shares it globally, and may not ask: the control that the rule can say no.
        var other = PlatformActorId.New();
        await _edges.AddTeacherEdgeAsync(TeacherStudentEdge.Open(other, Student), CancellationToken.None);
        profile.SetContactShared(TeacherContactDisclosureKind.Phone, shared: true, Now);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(ContactAskerRef.Teacher(other.Value), other));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAlreadyShared, Code(ex));
        Assert.Single(_requests.Rows);
    }

    [Fact]
    public async Task Send_FromATeacherWithNoEdge_ReadsAsClosed_BecauseTheWebClientHasAlreadyProvedWhoMayAsk()
    {
        var teacher = PlatformActorId.New();
        await ClosedProfileAsync();

        await AskAsync(ContactAskerRef.Teacher(teacher.Value), teacher);

        Assert.Single(_requests.Rows);
    }

    [Fact]
    public async Task Open_WritesTheChosenChannelsToTheOneSwitch_ForTeachersAndSpaces_AndRecordsTheAnswer()
    {
        var profile = await ClosedProfileAsync();
        var id = await AskAsync(Space, AdminOne);

        await Open().HandleAsync(new OpenContactRequestCommand(id, Student, Phone: true, Email: false), CancellationToken.None);

        var row = Assert.Single(_requests.Rows);
        Assert.Equal(ContactRequestStatus.Opened, row.Status);
        Assert.True(profile.ShareContactPhone);
        Assert.True(profile.ShareContactPhoneWithSpaces);
        Assert.False(profile.ShareContactEmail);
        Assert.False(profile.ShareContactEmailWithSpaces);
    }

    [Fact]
    public async Task Open_FromATeacher_ClearsAnOverrideOfNoOnThatEdge_SoTheTeacherReadsWhatWasOpened()
    {
        var teacher = PlatformActorId.New();
        var profile = await ClosedProfileAsync();
        var edge = TeacherStudentEdge.Open(teacher, Student);
        edge.SetContactDisclosureOverride(TeacherContactDisclosureKind.Phone, show: false, Now);
        await _edges.AddTeacherEdgeAsync(edge, CancellationToken.None);
        var id = await AskAsync(ContactAskerRef.Teacher(teacher.Value), teacher);

        await Open().HandleAsync(new OpenContactRequestCommand(id, Student, Phone: true, Email: false), CancellationToken.None);

        Assert.Null(edge.PhoneDisclosureOverride);
        Assert.True(edge.CanSeeContact(TeacherContactDisclosureKind.Phone, profile.ShareContactPhone));
    }

    [Fact]
    public async Task Open_FromATeacher_WhoseChannelWasRevoked_StillOpensThePersonsSwitch_AndTouchesNoOverride()
    {
        var teacher = PlatformActorId.New();
        var profile = await ClosedProfileAsync();
        var edge = TeacherStudentEdge.Open(teacher, Student);
        await _edges.AddTeacherEdgeAsync(edge, CancellationToken.None);
        var id = await AskAsync(ContactAskerRef.Teacher(teacher.Value), teacher);
        edge.RevokeChannel();

        await Open().HandleAsync(new OpenContactRequestCommand(id, Student, Phone: true, Email: false), CancellationToken.None);

        Assert.True(profile.ShareContactPhone);
        Assert.Null(edge.PhoneDisclosureOverride);
    }

    [Fact]
    public async Task Open_NeedsAChannel_AndLeavesTheRequestOpen()
    {
        await ClosedProfileAsync();
        var id = await AskAsync(Space, AdminOne);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Open().HandleAsync(new OpenContactRequestCommand(id, Student, Phone: false, Email: false), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskChannelRequired, Code(ex));
        Assert.Equal(ContactRequestStatus.Open, Assert.Single(_requests.Rows).Status);
    }

    [Fact]
    public async Task Answer_ByAnyoneButThePersonAsked_AnswersNotFound_TheSameAsAMissingId()
    {
        await ClosedProfileAsync();
        var id = await AskAsync(Space, AdminOne);
        var stranger = PlatformActorId.New();

        var open = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Open().HandleAsync(new OpenContactRequestCommand(id, stranger, true, false), CancellationToken.None));
        var decline = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Decline().HandleAsync(new DeclineContactRequestCommand(id, stranger), CancellationToken.None));
        var missing = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Decline().HandleAsync(new DeclineContactRequestCommand(ContactRequestId.New(), Student), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Relationships.ContactAskNotFound, Code(open));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAskNotFound, Code(decline));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAskNotFound, Code(missing));
        Assert.Equal(ContactRequestStatus.Open, Assert.Single(_requests.Rows).Status);
    }

    [Fact]
    public async Task Decline_RecordsTheAnswerTime()
    {
        await ClosedProfileAsync();
        var id = await AskAsync(Space, AdminOne);
        _now = Now.AddHours(5);

        await Decline().HandleAsync(new DeclineContactRequestCommand(id, Student), CancellationToken.None);

        var row = Assert.Single(_requests.Rows);
        Assert.Equal(ContactRequestStatus.Declined, row.Status);
        Assert.Equal(_now, row.AnsweredAtUtc);
    }

    [Fact]
    public async Task Anonymise_ForgetsWhoPressedAndTheReason_OnEveryRowOfThatRequester_AndASecondCallFindsNothing()
    {
        await ClosedProfileAsync();
        await AskAsync(Space, AdminOne, "перша причина");
        await AskAsync(OtherSpace, AdminOne, "друга причина");
        await AskAsync(ContactAskerRef.Space(Guid.NewGuid()), AdminTwo, "чужа причина");
        var handler = new AnonymiseContactRequestsHandler(_requests);

        var first = await handler.HandleAsync(new AnonymiseContactRequestsCommand(AdminOne), CancellationToken.None);
        var second = await handler.HandleAsync(new AnonymiseContactRequestsCommand(AdminOne), CancellationToken.None);

        Assert.Equal(2, first);
        Assert.Equal(0, second);
        Assert.DoesNotContain(_requests.Rows, r => r.RequestedBy == AdminOne);
        Assert.Equal(2, _requests.Rows.Count(r => r.Reason is null));
        Assert.Equal("чужа причина", _requests.Rows.Single(r => r.RequestedBy == AdminTwo).Reason);
    }

    // What the asker's button is derived from (DEC-422 item 2): only these four states, and after the waiting time the button is back.
    [Fact]
    public async Task AskState_IsNone_Sent_Declined_ThenNoneAgainAfterThirtyDays_AndOpened()
    {
        await ClosedProfileAsync();
        var query = new GetContactAskStateQuery(Space, Student);
        Assert.Equal(ContactAskState.None, await State().HandleAsync(query, CancellationToken.None));

        var id = await AskAsync(Space, AdminOne);
        Assert.Equal(ContactAskState.Sent, await State().HandleAsync(query, CancellationToken.None));

        await Decline().HandleAsync(new DeclineContactRequestCommand(id, Student), CancellationToken.None);
        _now = Now + ContactRequest.WaitAfterDecline - TimeSpan.FromMinutes(1);
        Assert.Equal(ContactAskState.Declined, await State().HandleAsync(query, CancellationToken.None));
        _now = Now + ContactRequest.WaitAfterDecline;
        Assert.Equal(ContactAskState.None, await State().HandleAsync(query, CancellationToken.None));

        var again = await AskAsync(Space, AdminOne);
        await Open().HandleAsync(new OpenContactRequestCommand(again, Student, true, true), CancellationToken.None);
        Assert.Equal(ContactAskState.Opened, await State().HandleAsync(query, CancellationToken.None));
    }

    private ExpireContactRequestsHandler Expire() => new(_requests, Microsoft.Extensions.Logging.Abstractions.NullLogger<ExpireContactRequestsHandler>.Instance);

    // DEC-422 item 10 (D52-X7a): thirty days without an answer lapse the ask; the asker's state reads «Expired» and may ask again AT ONCE (no waiting time, unlike a decline).
    [Fact]
    public async Task AnAskNobodyAnswered_ExpiresAfterThirtyDays_ReadsExpired_AndTheAskerMayAskAgainAtOnce()
    {
        await ClosedProfileAsync();
        var query = new GetContactAskStateQuery(Space, Student);
        var id = await AskAsync(Space, AdminOne);

        _now = Now + ContactRequest.ExpiresAfter - TimeSpan.FromMinutes(1);
        Assert.Equal(0, await Expire().HandleAsync(new ExpireContactRequestsCommand(_now), CancellationToken.None));
        Assert.Equal(ContactAskState.Sent, await State().HandleAsync(query, CancellationToken.None));

        _now = Now + ContactRequest.ExpiresAfter;
        Assert.Equal(1, await Expire().HandleAsync(new ExpireContactRequestsCommand(_now), CancellationToken.None));
        Assert.Equal(ContactRequestStatus.Expired, _requests.Rows.Single(r => r.Id == id).Status);
        Assert.Equal(ContactAskState.Expired, await State().HandleAsync(query, CancellationToken.None));

        var again = await AskAsync(Space, AdminTwo);
        Assert.NotEqual(id, again);
        Assert.Equal(ContactAskState.Sent, await State().HandleAsync(query, CancellationToken.None));
    }

    [Fact]
    public async Task TheExpirySweep_ExpiresEachRowItself_AndLeavesARowTheStudentAnsweredWhileItHeldIt()
    {
        await ClosedProfileAsync();
        var first = await AskAsync(Space, AdminOne);
        var second = await AskAsync(OtherSpace, AdminOne);
        _requests.LoseRaceFor.Add(first);

        _now = Now + ContactRequest.ExpiresAfter;
        var expired = await Expire().HandleAsync(new ExpireContactRequestsCommand(_now), CancellationToken.None);

        Assert.Equal(1, expired);
        Assert.Equal(ContactRequestStatus.Expired, _requests.Rows.Single(r => r.Id == second).Status);
    }

    [Fact]
    public async Task AnAnsweredRequest_IsNeverExpired()
    {
        await ClosedProfileAsync();
        var id = await AskAsync(Space, AdminOne);
        await Decline().HandleAsync(new DeclineContactRequestCommand(id, Student), CancellationToken.None);

        _now = Now + ContactRequest.ExpiresAfter + TimeSpan.FromDays(10);
        Assert.Equal(0, await Expire().HandleAsync(new ExpireContactRequestsCommand(_now), CancellationToken.None));
        Assert.Equal(ContactRequestStatus.Declined, _requests.Rows.Single().Status);
    }

    [Fact]
    public async Task AskState_OfAnotherAskersRequest_ReadsNone()
    {
        await ClosedProfileAsync();
        await AskAsync(OtherSpace, AdminOne);

        Assert.Equal(ContactAskState.None, await State().HandleAsync(new GetContactAskStateQuery(Space, Student), CancellationToken.None));
    }

    [Fact]
    public async Task TheSheet_IsForThePersonAskedOnly()
    {
        await ClosedProfileAsync();
        var id = await AskAsync(Space, AdminOne, "причина");
        var sheet = new GetContactRequestForStudentHandler(_requests);

        var shown = await sheet.HandleAsync(new GetContactRequestForStudentQuery(id, Student), CancellationToken.None);
        Assert.Equal("причина", shown.Reason);
        Assert.Equal(Space, shown.Asker);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sheet.HandleAsync(new GetContactRequestForStudentQuery(id, PlatformActorId.New()), CancellationToken.None));
        Assert.Equal(DomainErrorCodes.Relationships.ContactAskNotFound, Code(ex));
    }

    private sealed class FixedClock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }
}
