using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Feedback;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public class FeedbackSubmissionTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 19, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    [Fact]
    public void Capture_SetsState_AndRaisesFeedbackSubmissionCaptured()
    {
        var attribution = AttributionInfo.Capture("google", "cpc", "spring", null, null, "example.com");

        var submission = FeedbackSubmission.Capture(
            "Margaret", "Visitor@Example.com", "Something looks broken on /pricing", attribution, Now);

        Assert.Equal("Margaret", submission.Name);
        // Email is normalized (trimmed + lower-cased) by the Email VO.
        Assert.Equal("visitor@example.com", submission.Email!.Value.Value);
        Assert.Equal("Something looks broken on /pricing", submission.Message);
        Assert.Equal(attribution, submission.Attribution);
        Assert.Equal(Now, submission.SubmittedAtUtc);

        var evt = Assert.IsType<FeedbackSubmissionCaptured>(Assert.Single(submission.DomainEvents));
        Assert.Equal(submission.Id, evt.SubmissionId);
        Assert.Equal("Margaret", evt.Name);
        Assert.Equal("visitor@example.com", evt.Email!.Value.Value);
        Assert.Equal("Something looks broken on /pricing", evt.Message);
        Assert.Equal(Now, evt.SubmittedAtUtc);
    }

    [Fact]
    public void Capture_AllowsNoNameAndNoEmail()
    {
        var submission = FeedbackSubmission.Capture(null, null, "Just a thought", attribution: null, Now);

        Assert.Null(submission.Name);
        Assert.Null(submission.Email);
        Assert.Equal("Just a thought", submission.Message);
    }

    [Fact]
    public void Capture_TrimsFields_AndNormalizesBlankNameToNull()
    {
        var submission = FeedbackSubmission.Capture("   ", "you@example.com", "  A message  ", attribution: null, Now);

        Assert.Null(submission.Name);
        Assert.Equal("A message", submission.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Capture_Throws_WhenMessageMissing(string? message)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => FeedbackSubmission.Capture("Margaret", "you@example.com", message, null, Now));

        Assert.Equal("feedback.message_required", ex.Message);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("no-at-sign.example.com")]
    public void Capture_Throws_WhenEmailGivenButInvalid(string? email)
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => FeedbackSubmission.Capture("Margaret", email, "A message", null, Now));

        Assert.Equal("feedback.email_invalid", ex.Message);
    }

    [Fact]
    public void Capture_Throws_WhenNameTooLong()
    {
        var name = new string('a', FeedbackSubmission.MaxNameLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(
            () => FeedbackSubmission.Capture(name, null, "A message", null, Now));

        Assert.Equal("feedback.name_too_long", ex.Message);
    }

    [Fact]
    public void Capture_Throws_WhenMessageTooLong()
    {
        var message = new string('a', FeedbackSubmission.MaxMessageLength + 1);

        var ex = Assert.Throws<InvalidOperationException>(
            () => FeedbackSubmission.Capture("Margaret", null, message, null, Now));

        Assert.Equal("feedback.message_too_long", ex.Message);
    }

    [Fact]
    public void Capture_AcceptsValues_AtTheLengthLimit()
    {
        var name = new string('a', FeedbackSubmission.MaxNameLength);
        var message = new string('b', FeedbackSubmission.MaxMessageLength);

        var submission = FeedbackSubmission.Capture(name, null, message, null, Now);

        Assert.Equal(name, submission.Name);
        Assert.Equal(message, submission.Message);
    }
    [Fact]
    public void Capture_LeavesSubmittedByNull_WhenNoSubmitterGiven()
    {
        // The anonymous and the did-not-opt-in cases both call Capture with no submitter — which is
        // almost every submission, so the reach-back id (DEC-160/#6975) is absent by default.
        var submission = FeedbackSubmission.Capture("Margaret", null, "A message", null, Now);

        Assert.Null(submission.SubmittedBy);
    }

    [Fact]
    public void Capture_RecordsSubmittedBy_WhenSubmitterOptedIn()
    {
        var submitter = PlatformActorId.New();

        var submission = FeedbackSubmission.Capture(
            "Margaret", "you@example.com", "A message", null, Now, submittedBy: submitter);

        Assert.Equal(submitter, submission.SubmittedBy);
        // SubmittedBy is a reach-back reference, not ownership: it does not touch the operator-resolution
        // state, and the message still starts New with no resolver.
        Assert.Equal(FeedbackSubmissionStatus.New, submission.Status);
        Assert.Null(submission.ResolvedBy);
    }

    [Fact]
    public void Capture_WithoutTypeContextOrChannel_LeavesThemUnspecified()
    {
        var submission = FeedbackSubmission.Capture(null, "a@example.com", "hello", null, Now);

        Assert.Equal(FeedbackKind.Unspecified, submission.Kind);
        Assert.Equal(FeedbackReplyChannel.Unspecified, submission.ReplyChannel);
        Assert.Null(submission.Screen);
        Assert.Null(submission.AppVersion);
        Assert.Null(submission.TraceId);
    }

    [Fact]
    public void Capture_RecordsTheTypeTheContextAndTheChannel_TrimmedAndBlankAsNull()
    {
        var submission = FeedbackSubmission.Capture(
            null, "a@example.com", "hello", null, Now,
            kind: FeedbackKind.Bug, screen: "  Оплата заняття  ", appVersion: "  ", traceId: "4bf92f3577b34da6a3ce929d0e0e4736",
            replyChannel: FeedbackReplyChannel.Email);

        Assert.Equal(FeedbackKind.Bug, submission.Kind);
        Assert.Equal("Оплата заняття", submission.Screen);
        Assert.Null(submission.AppVersion);
        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", submission.TraceId);
        Assert.Equal(FeedbackReplyChannel.Email, submission.ReplyChannel);
    }

    [Fact]
    public void Capture_Throws_WhenTheSenderChoosesDuplicate()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            FeedbackSubmission.Capture(null, "a@example.com", "hello", null, Now, kind: FeedbackKind.Duplicate));

        Assert.Equal("feedback.kind_invalid", ex.Message);
    }

    [Fact]
    public void Capture_Throws_WhenEmailIsTheReplyChannelButThereIsNoAddress()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            FeedbackSubmission.Capture(null, null, "hello", null, Now, replyChannel: FeedbackReplyChannel.Email));

        Assert.Equal("feedback.reply_channel_needs_email", ex.Message);
    }

    [Theory]
    [InlineData(FeedbackReplyChannel.None)]
    [InlineData(FeedbackReplyChannel.Telegram)]
    public void Capture_AcceptsAChannelThatNeedsNoAddress_WithoutOne(FeedbackReplyChannel channel)
    {
        var submission = FeedbackSubmission.Capture(null, null, "hello", null, Now, replyChannel: channel);

        Assert.Equal(channel, submission.ReplyChannel);
    }

    [Theory]
    [InlineData(FeedbackSubmission.MaxScreenLength + 1, "feedback.screen_too_long")]
    [InlineData(FeedbackSubmission.MaxAppVersionLength + 1, "feedback.app_version_too_long")]
    [InlineData(FeedbackSubmission.MaxTraceIdLength + 1, "feedback.trace_id_too_long")]
    public void Capture_Throws_WhenAContextValueIsTooLong(int length, string key)
    {
        var tooLong = new string('x', length);

        var ex = Assert.Throws<InvalidOperationException>(() => FeedbackSubmission.Capture(
            null, "a@example.com", "hello", null, Now,
            screen: key.Contains("screen") ? tooLong : null,
            appVersion: key.Contains("app_version") ? tooLong : null,
            traceId: key.Contains("trace") ? tooLong : null));

        Assert.Equal(key, ex.Message);
    }

    [Fact]
    public void EffectiveReplyChannel_ForAPreChoiceMessage_IsEmailWhenItHasAnAddress_AndNoneWhenItDoesNot()
    {
        var withAddress = FeedbackSubmission.Capture(null, "a@example.com", "hello", null, Now);
        var without = FeedbackSubmission.Capture(null, null, "hello", null, Now);

        Assert.Equal(FeedbackReplyChannel.Email, withAddress.EffectiveReplyChannel);
        Assert.Equal(FeedbackReplyChannel.None, without.EffectiveReplyChannel);
    }

    [Fact]
    public void MarkReplied_RecordsWhen_AndIsRefusedForASenderWhoAskedForNoReply()
    {
        var answerable = FeedbackSubmission.Capture(null, "a@example.com", "hello", null, Now, replyChannel: FeedbackReplyChannel.Email);
        var silent = FeedbackSubmission.Capture(null, null, "hello", null, Now, replyChannel: FeedbackReplyChannel.None);

        answerable.MarkReplied(Now.AddHours(1));
        var ex = Assert.Throws<InvalidOperationException>(() => silent.MarkReplied(Now.AddHours(1)));

        Assert.Equal(Now.AddHours(1), answerable.RepliedAtUtc);
        Assert.Equal("feedback.reply_not_wanted", ex.Message);
        Assert.Null(silent.RepliedAtUtc);
    }

    [Fact]
    public void Capture_RecordsTheSpaceAndTheTick_AndRefusesATickWithoutASpace()
    {
        var space = Guid.NewGuid();

        var withSpace = FeedbackSubmission.Capture(null, "a@example.com", "hello", null, Now, contextSpaceId: space, handOverAllowed: true);
        var ex = Assert.Throws<InvalidOperationException>(() =>
            FeedbackSubmission.Capture(null, "a@example.com", "hello", null, Now, handOverAllowed: true));

        Assert.Equal(space, withSpace.ContextSpaceId);
        Assert.True(withSpace.HandOverAllowed);
        Assert.Equal("feedback.hand_over_needs_context", ex.Message);
    }

    [Fact]
    public void Capture_TreatsAnEmptySpaceIdAsNoSpace()
    {
        var submission = FeedbackSubmission.Capture(null, "a@example.com", "hello", null, Now, contextSpaceId: Guid.Empty);

        Assert.Null(submission.ContextSpaceId);
    }

    private static FeedbackSubmission NewSubmission() =>
        FeedbackSubmission.Capture("Margaret", "you@example.com", "Something looks broken", null, Now);

    [Fact]
    public void Capture_StartsNew_WithNoResolver()
    {
        var submission = NewSubmission();

        Assert.Equal(FeedbackSubmissionStatus.New, submission.Status);
        Assert.Null(submission.ResolvedBy);
        Assert.Null(submission.ResolvedAtUtc);
    }

    [Fact]
    public void Start_MovesNewToInProgress_WithoutRecordingAResolver()
    {
        var submission = NewSubmission();

        submission.Start();

        Assert.Equal(FeedbackSubmissionStatus.InProgress, submission.Status);
        Assert.Null(submission.ResolvedBy);
        Assert.Null(submission.ResolvedAtUtc);
    }

    [Fact]
    public void Start_RefusesAMessageAlreadyInProgress()
    {
        var submission = NewSubmission();
        submission.Start();

        var ex = Assert.Throws<InvalidOperationException>(submission.Start);

        Assert.Equal("feedback.invalid_transition", ex.Message);
    }

    [Fact]
    public void Resolve_FromNew_RecordsWhoAndWhen()
    {
        var submission = NewSubmission();

        submission.Resolve(Operator, Now.AddHours(2));

        Assert.Equal(FeedbackSubmissionStatus.Resolved, submission.Status);
        Assert.Equal(Operator, submission.ResolvedBy);
        Assert.Equal(Now.AddHours(2), submission.ResolvedAtUtc);
    }

    [Fact]
    public void Resolve_FromInProgress_RecordsWhoAndWhen()
    {
        var submission = NewSubmission();
        submission.Start();

        submission.Resolve(Operator, Now.AddHours(2));

        Assert.Equal(FeedbackSubmissionStatus.Resolved, submission.Status);
        Assert.Equal(Operator, submission.ResolvedBy);
    }

    [Fact]
    public void Resolve_RefusesASecondResolution_AndKeepsTheFirstRecord()
    {
        var submission = NewSubmission();
        var first = PlatformActorId.New();
        submission.Resolve(first, Now.AddHours(1));

        var ex = Assert.Throws<InvalidOperationException>(
            () => submission.Resolve(PlatformActorId.New(), Now.AddHours(5)));

        Assert.Equal("feedback.invalid_transition", ex.Message);
        Assert.Equal(first, submission.ResolvedBy);
        Assert.Equal(Now.AddHours(1), submission.ResolvedAtUtc);
    }

    [Fact]
    public void Start_RefusesAResolvedMessage_ThereIsNoReopen()
    {
        var submission = NewSubmission();
        submission.Resolve(Operator, Now);

        var ex = Assert.Throws<InvalidOperationException>(submission.Start);

        Assert.Equal("feedback.invalid_transition", ex.Message);
        Assert.Equal(FeedbackSubmissionStatus.Resolved, submission.Status);
    }

    // #6977 / DEC-160 — status notifications to an opted-in submitter. The status events carry ONLY the
    // submission id, never SubmittedBy: the reach-back id lives solely in the aggregate column that
    // MarkSubmitterNotified clears, and copying it into a never-purged outbox payload would outlive that
    // clear. The outbox handler resolves "who to tell" from the aggregate at handle time instead.

    private static FeedbackSubmission OptedInSubmission(PlatformActorId submitter)
    {
        var submission = FeedbackSubmission.Capture(
            "Margaret", "you@example.com", "Something looks broken", null, Now, submittedBy: submitter);
        submission.ClearDomainEvents();
        return submission;
    }

    [Fact]
    public void Start_RaisesStarted_WithOnlyTheSubmissionId()
    {
        var submission = OptedInSubmission(PlatformActorId.New());

        submission.Start();

        // DEC-160: the status event carries only the submission id — the reach-back actor is resolved from
        // the aggregate at handle time, never copied into the (never-purged) outbox payload.
        var evt = Assert.IsType<FeedbackSubmissionStarted>(Assert.Single(submission.DomainEvents));
        Assert.Equal(submission.Id, evt.SubmissionId);
    }

    [Fact]
    public void LinkIssue_RaisesIssueLinked_WithOnlyTheSubmissionId_WhenNumberGiven()
    {
        var submission = OptedInSubmission(PlatformActorId.New());

        submission.LinkIssue(4242);

        var evt = Assert.IsType<FeedbackIssueLinked>(Assert.Single(submission.DomainEvents));
        Assert.Equal(submission.Id, evt.SubmissionId);
    }

    [Fact]
    public void LinkIssue_PutsANewOrInWorkMessageInThePlan()
    {
        var fresh = OptedInSubmission(PlatformActorId.New());
        var inWork = OptedInSubmission(PlatformActorId.New());
        inWork.Start();

        fresh.LinkIssue(4242);
        inWork.LinkIssue(4242);

        Assert.Equal(FeedbackSubmissionStatus.Planned, fresh.Status);
        Assert.Equal(FeedbackSubmissionStatus.Planned, inWork.Status);
    }

    [Fact]
    public void LinkIssue_ClearingTheLink_TakesAPlannedMessageBackToInWork()
    {
        var submission = OptedInSubmission(PlatformActorId.New());
        submission.LinkIssue(4242);

        submission.LinkIssue(null);

        Assert.Equal(FeedbackSubmissionStatus.InProgress, submission.Status);
    }

    [Fact]
    public void Planned_CanBeResolved_ButNotStartedAgain()
    {
        var submission = OptedInSubmission(PlatformActorId.New());
        submission.LinkIssue(4242);

        var ex = Assert.Throws<InvalidOperationException>(() => submission.Start());
        submission.Resolve(Operator, Now.AddHours(2));

        Assert.Equal("feedback.invalid_transition", ex.Message);
        Assert.Equal(FeedbackSubmissionStatus.Resolved, submission.Status);
    }

    [Fact]
    public void LinkIssue_RaisesNothing_WhenClearingTheLink()
    {
        var submission = OptedInSubmission(PlatformActorId.New());
        submission.LinkIssue(4242);
        submission.ClearDomainEvents();

        // Clearing the link (a null number) is not news to the submitter — there is no "un-created".
        submission.LinkIssue(null);

        Assert.Empty(submission.DomainEvents);
        Assert.Null(submission.LinkedIssueNumber);
    }

    [Fact]
    public void Resolve_RaisesResolvedWithoutIssue_WithOnlyTheSubmissionId_WhenNoLinkedIssue()
    {
        var submission = OptedInSubmission(PlatformActorId.New());

        submission.Resolve(Operator, Now.AddHours(2));

        var evt = Assert.IsType<FeedbackSubmissionResolvedWithoutIssue>(Assert.Single(submission.DomainEvents));
        Assert.Equal(submission.Id, evt.SubmissionId);
        // The id to notify is still held on the aggregate until the terminal handler's delivery-confirmed
        // clear; it is read from there, not carried on this event.
        Assert.NotNull(submission.SubmittedBy);
    }

    [Fact]
    public void Resolve_RaisesNothing_WhenALinkedIssueIsPresent()
    {
        var submission = OptedInSubmission(PlatformActorId.New());
        submission.LinkIssue(4242);
        submission.ClearDomainEvents();

        // A linked-issue submission keeps SubmittedBy through Resolve — #6976's derived "released"
        // notification is what reaches that submitter and clears the id, so Resolve raises nothing here.
        submission.Resolve(Operator, Now.AddHours(2));

        Assert.Empty(submission.DomainEvents);
        // The id survives Resolve for #6976 to act on; #6977 does not clear it on the linked-issue path.
        Assert.NotNull(submission.SubmittedBy);
    }

    [Fact]
    public void MarkSubmitterNotified_ClearsSubmittedBy()
    {
        var submission = OptedInSubmission(PlatformActorId.New());
        Assert.NotNull(submission.SubmittedBy);

        submission.MarkSubmitterNotified();

        Assert.Null(submission.SubmittedBy);
    }

    [Fact]
    public void MarkSubmitterNotified_IsIdempotent()
    {
        var submission = OptedInSubmission(PlatformActorId.New());

        submission.MarkSubmitterNotified();
        submission.MarkSubmitterNotified();

        Assert.Null(submission.SubmittedBy);
    }

    // #11550 (D52-X41) — the support thread the report's text went into: kept once, so the operator's thread can show the report and pass it on.
    [Fact]
    public void AttachSupportThread_KeepsTheThread_AndTheSameThreadAgainChangesNothing()
    {
        var submission = FeedbackSubmission.Capture(null, null, "Не працює оплата", attribution: null, Now);
        var thread = Guid.NewGuid();
        Assert.Null(submission.SupportThreadId);

        submission.AttachSupportThread(thread);
        submission.AttachSupportThread(thread);

        Assert.Equal(thread, submission.SupportThreadId);
    }

    [Fact]
    public void AttachSupportThread_RefusesAnotherThread_AndAnEmptyOne()
    {
        var submission = FeedbackSubmission.Capture(null, null, "Не працює оплата", attribution: null, Now);
        var thread = Guid.NewGuid();
        submission.AttachSupportThread(thread);

        Assert.Equal("feedback.thread_already_attached", Assert.Throws<InvalidOperationException>(() => submission.AttachSupportThread(Guid.NewGuid())).Message);
        Assert.Equal(thread, submission.SupportThreadId);
        var fresh = FeedbackSubmission.Capture(null, null, "Ще одне", attribution: null, Now);
        Assert.Equal("feedback.thread_invalid", Assert.Throws<InvalidOperationException>(() => fresh.AttachSupportThread(Guid.Empty)).Message);
    }
}
