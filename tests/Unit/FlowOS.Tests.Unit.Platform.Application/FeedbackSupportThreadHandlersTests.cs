using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #11550 (D52-X41) — the newest report written into a support thread: the endpoint attaches the thread once, and the operator's thread reads the report's type, screen, TraceId and
// hand-over state from it — never the sender's name, address or text.
public sealed class FeedbackSupportThreadHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeFeedbackSubmissionRepository _repository = new();

    private FeedbackSubmission Stored(bool handOverAllowed = false, Guid? space = null)
    {
        var submission = FeedbackSubmission.Capture(
            "Ірина", "iryna@example.com", "Гроші списались, а запису немає", attribution: null, Now, PlatformActorId.New(),
            FeedbackKind.Bug, "Оплата заняття", "2026.11.26+abc", "7f3a91c2", FeedbackReplyChannel.Conversation, space, handOverAllowed);
        _repository.AddAsync(submission, default).GetAwaiter().GetResult();
        return submission;
    }

    [Fact]
    public async Task Attach_KeepsTheThreadOnTheReport_AndSavesOnce()
    {
        var submission = Stored();
        var thread = Guid.NewGuid();

        await new AttachFeedbackSupportThreadHandler(_repository).HandleAsync(new AttachFeedbackSupportThreadCommand(submission.Number, thread), default);

        Assert.Equal(thread, submission.SupportThreadId);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task Attach_ForAReportThatIsNotThere_IsRefused()
    {
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new AttachFeedbackSupportThreadHandler(_repository).HandleAsync(new AttachFeedbackSupportThreadCommand(404, Guid.NewGuid()), default));

        Assert.Equal("feedback.not_found", thrown.Message);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task TheThreadsReport_CarriesTypeScreenTraceAndHandOver_AndNothingOfTheSender()
    {
        var space = Guid.NewGuid();
        var submission = Stored(handOverAllowed: true, space: space);
        var thread = Guid.NewGuid();
        submission.AttachSupportThread(thread);

        var report = await new GetFeedbackForSupportThreadHandler(_repository).HandleAsync(new GetFeedbackForSupportThreadQuery(thread), default);

        Assert.NotNull(report);
        Assert.Equal(submission.Id.Value, report.SubmissionId);
        Assert.Equal(FeedbackKind.Bug, report.Kind);
        Assert.Equal("Оплата заняття", report.Screen);
        Assert.Equal("7f3a91c2", report.TraceId);
        Assert.True(report.HasSpace);
        Assert.True(report.HandOverAllowed);
        Assert.False(report.HandedOver);
        Assert.DoesNotContain(typeof(FeedbackForThread).GetProperties(), p => p.Name is "Name" or "Email" or "Message");
    }

    [Fact]
    public async Task AThreadThatDidNotBeginWithAReport_HasNone()
    {
        Stored();

        Assert.Null(await new GetFeedbackForSupportThreadHandler(_repository).HandleAsync(new GetFeedbackForSupportThreadQuery(Guid.NewGuid()), default));
    }
}
