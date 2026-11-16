using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Feedback;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7586 layer 4 — a message goes to the space only with the sender's tick, once, carrying the text and the TraceId and never a contact.
public class HandOverFeedbackSubmissionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Space = Guid.Parse("5a5a5a5a-0000-4000-8000-0000000000aa");

    private readonly FakeFeedbackSubmissionRepository _repository = new();
    private readonly RecordingOperatorAuditRepository _audit = new();
    private readonly RecordingHandOver _handOver = new();

    private HandOverFeedbackSubmissionHandler Handler() => new(_repository, _handOver, _audit.Trail(), new FixedClock(Now));

    private async Task<FeedbackSubmission> AddAsync(Guid? space, bool tick)
    {
        var submission = FeedbackSubmission.Capture(
            "Margaret", "private@example.com", "Money was taken and there is no booking", null, Now.AddHours(-3),
            screen: "Оплата заняття", traceId: "7f3a91c2", contextSpaceId: space, handOverAllowed: tick);
        await _repository.AddAsync(submission, CancellationToken.None);
        return submission;
    }

    private static HandOverFeedbackSubmissionCommand Command(FeedbackSubmission s) => new(s.Id, TestOperator.Context, "a reason for the audit");

    [Fact]
    public async Task HandOver_TellsTheSpace_WithTheTextTheNumberAndTheTraceId_AndNoContact()
    {
        var submission = await AddAsync(Space, tick: true);

        await Handler().HandleAsync(Command(submission), CancellationToken.None);

        var notice = Assert.Single(_handOver.Notices);
        Assert.Equal(Space, notice.SpaceId);
        Assert.Equal("Money was taken and there is no booking", notice.Text);
        Assert.Equal("7f3a91c2", notice.TraceId);
        Assert.Equal("Оплата заняття", notice.Screen);
        Assert.Equal(submission.Number, notice.Number);
        // The notice type has no member for a name, an address or an actor: there is nothing to leak, which is the guarantee.
        Assert.DoesNotContain(typeof(FeedbackHandOverNotice).GetProperties(),
            p => p.Name.Contains("Email") || p.Name.Contains("Name") || p.Name.Contains("Actor") || p.Name.Contains("Submitted"));
        Assert.Equal(Now, submission.HandedOverAtUtc);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(OperatorAuditActions.FeedbackHandOver, entry.Action);
        Assert.Equal(Space, entry.SubjectStudioId);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task HandOver_WithoutTheSendersTick_IsImpossible_AndTellsNobody()
    {
        var submission = await AddAsync(Space, tick: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(submission), CancellationToken.None));

        Assert.Equal("feedback.hand_over_not_allowed", ex.Message);
        Assert.Empty(_handOver.Notices);
        Assert.Empty(_audit.Entries);
        Assert.Null(submission.HandedOverAtUtc);
    }

    [Fact]
    public async Task HandOver_WithoutASpace_IsImpossible()
    {
        var submission = await AddAsync(space: null, tick: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(submission), CancellationToken.None));

        Assert.Equal("feedback.hand_over_not_allowed", ex.Message);
    }

    [Fact]
    public async Task HandOver_TwiceIsRefused_SoTheHostsAreNotToldTwice()
    {
        var submission = await AddAsync(Space, tick: true);
        await Handler().HandleAsync(Command(submission), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(submission), CancellationToken.None));

        Assert.Equal("feedback.already_handed_over", ex.Message);
        Assert.Single(_handOver.Notices);
    }

    [Fact]
    public async Task HandOver_ToASpaceWithNobodyToTell_IsRefused_AndNotAuditedOrMarked()
    {
        var submission = await AddAsync(Space, tick: true);
        _handOver.Reached = 0;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Command(submission), CancellationToken.None));

        Assert.Equal("feedback.hand_over_no_recipient", ex.Message);
        Assert.Empty(_audit.Entries);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task HandOver_Throws_WhenTheSubmissionIsNotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(new HandOverFeedbackSubmissionCommand(FeedbackSubmissionId.New(), TestOperator.Context, "a reason for the audit"), CancellationToken.None));

        Assert.Equal("feedback.not_found", ex.Message);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingHandOver : IFeedbackSpaceHandOver
    {
        public List<FeedbackHandOverNotice> Notices { get; } = [];
        public int Reached { get; set; } = 2;

        public Task<int> DeliverAsync(FeedbackHandOverNotice notice, CancellationToken cancellationToken)
        {
            if (Reached > 0)
                Notices.Add(notice);
            return Task.FromResult(Reached);
        }
    }
}
