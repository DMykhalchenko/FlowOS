using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Feedback;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7586 layer 3 — the answer reaches the channel the sender chose, only that channel, and leaves an audit entry without the text.
public class ReplyToFeedbackSubmissionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeFeedbackSubmissionRepository _repository = new();
    private readonly RecordingOperatorAuditRepository _audit = new();
    private readonly RecordingDelivery _delivery = new();
    private readonly TimeProvider _time = new FixedClock(Now);

    private ReplyToFeedbackSubmissionHandler Handler() => new(_repository, _delivery, _audit.Trail(), _time);

    private async Task<FeedbackSubmission> AddAsync(
        string? email = "you@example.com", FeedbackReplyChannel channel = FeedbackReplyChannel.Email, PlatformActorId? actor = null)
    {
        var submission = FeedbackSubmission.Capture("Margaret", email, "It is broken", null, Now.AddHours(-3), actor, replyChannel: channel);
        await _repository.AddAsync(submission, CancellationToken.None);
        return submission;
    }

    private static ReplyToFeedbackSubmissionCommand Command(FeedbackSubmission s, string? text = "Fixed in the next release") =>
        new(s.Id, text, TestOperator.Context, "a reason for the audit");

    [Fact]
    public async Task Reply_DeliversToTheChosenEmail_MarksItReplied_AuditsIt_AndSaves()
    {
        var submission = await AddAsync();

        await Handler().HandleAsync(Command(submission), CancellationToken.None);

        var sent = Assert.Single(_delivery.Sent);
        Assert.Equal(FeedbackReplyChannel.Email, sent.Channel);
        Assert.Equal("you@example.com", sent.Email);
        Assert.Equal("Fixed in the next release", sent.Text);
        Assert.Equal(Now, submission.RepliedAtUtc);
        Assert.Equal(1, _repository.SaveCount);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(OperatorAuditActions.FeedbackReply, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.FeedbackSubmission, entry.SubjectKind);
        Assert.Equal(submission.Id.Value, entry.SubjectId);
        Assert.Equal("a reason for the audit", entry.Reason);
    }

    [Fact]
    public async Task Reply_ByTelegram_CarriesTheReachBackActor_NotTheEmail()
    {
        var actor = PlatformActorId.New();
        var submission = await AddAsync(email: null, FeedbackReplyChannel.Telegram, actor);

        await Handler().HandleAsync(Command(submission), CancellationToken.None);

        var sent = Assert.Single(_delivery.Sent);
        Assert.Equal(FeedbackReplyChannel.Telegram, sent.Channel);
        Assert.Equal(actor, sent.Actor);
    }

    [Fact]
    public async Task Reply_AnAnsweredPreChoiceMessage_GoesToTheAddressItCarries()
    {
        var submission = await AddAsync(channel: FeedbackReplyChannel.Unspecified);

        await Handler().HandleAsync(Command(submission), CancellationToken.None);

        Assert.Equal(FeedbackReplyChannel.Email, Assert.Single(_delivery.Sent).Channel);
    }

    [Fact]
    public async Task Reply_IsRefused_WhenTheSenderAskedForNoReply_AndNothingIsSent()
    {
        var submission = await AddAsync(email: null, FeedbackReplyChannel.None, PlatformActorId.New());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(submission), CancellationToken.None));

        Assert.Equal("feedback.reply_not_wanted", ex.Message);
        Assert.Empty(_delivery.Sent);
        Assert.Null(submission.RepliedAtUtc);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData(FeedbackReplyOutcome.NoChannel, "feedback.reply_no_channel")]
    [InlineData(FeedbackReplyOutcome.Failed, "feedback.reply_not_delivered")]
    public async Task Reply_IsNotMarkedOrAudited_WhenTheDeliveryDidNotGo(FeedbackReplyOutcome outcome, string expectedKey)
    {
        var submission = await AddAsync();
        _delivery.Outcome = outcome;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(submission), CancellationToken.None));

        Assert.Equal(expectedKey, ex.Message);
        Assert.Null(submission.RepliedAtUtc);
        Assert.Empty(_audit.Entries);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Theory]
    [InlineData(null, "feedback.reply_text_required")]
    [InlineData("   ", "feedback.reply_text_required")]
    public async Task Reply_Throws_WhenThereIsNoText(string? text, string expectedKey)
    {
        var submission = await AddAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(submission, text), CancellationToken.None));

        Assert.Equal(expectedKey, ex.Message);
        Assert.Empty(_delivery.Sent);
    }

    [Fact]
    public async Task Reply_Throws_WhenTheTextIsTooLong()
    {
        var submission = await AddAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(Command(submission, new string('x', FeedbackSubmission.MaxReplyLength + 1)), CancellationToken.None));

        Assert.Equal("feedback.reply_text_too_long", ex.Message);
    }

    [Fact]
    public async Task Reply_Throws_WhenTheSubmissionIsNotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(
            new ReplyToFeedbackSubmissionCommand(FeedbackSubmissionId.New(), "hello", TestOperator.Context, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("feedback.not_found", ex.Message);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingDelivery : IFeedbackReplyDelivery
    {
        public List<FeedbackReplyDelivery> Sent { get; } = [];
        public FeedbackReplyOutcome Outcome { get; set; } = FeedbackReplyOutcome.Sent;

        public Task<FeedbackReplyOutcome> DeliverAsync(FeedbackReplyDelivery delivery, CancellationToken cancellationToken)
        {
            if (Outcome is FeedbackReplyOutcome.Sent)
                Sent.Add(delivery);
            return Task.FromResult(Outcome);
        }
    }
}
